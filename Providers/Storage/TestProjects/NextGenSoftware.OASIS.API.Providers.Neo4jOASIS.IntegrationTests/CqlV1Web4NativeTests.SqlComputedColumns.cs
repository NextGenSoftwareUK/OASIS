extern alias ShippingWeb4;

using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using CqlCompiler = ShippingWeb4::NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql.CqlV1Compiler;
using SqlCompiler = ShippingWeb4::NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql.CqlTextCompiler;
using Projection = ShippingWeb4::NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data.CqlProjectionV1Request;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    [DataTestMethod]
    [DataRow("MongoDBOASIS")]
    [DataRow("SQLLiteDBOASIS")]
    [DataRow("Neo4jOASIS")]
    public Task NativeSqlComputedColumnsPreserveScopeAndTypedResults(string providerName)
        => RunGroupedDistinctNativeFixture(providerName, false, nativeJourney: VerifySqlComputedColumns,
            nativeJourneySuffix: "-sql-computed-columns-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifySqlComputedColumns(IOASISStorageProvider provider,
        List<Guid> owned, Dictionary<string, long> timings)
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var adapter = (ICosmicQueryProjectionStorageProvider)provider;
        var actor = Guid.NewGuid();
        async Task<Guid> Seed(Guid owner, string name, string description, int rank, int? stock)
        {
            var id = Guid.NewGuid();
            owned.Add(id);
            var metadata = new Dictionary<string, object> { ["rank"] = rank, ["stock"] = stock };
            if (description != null) metadata["label"] = description;
            var result = await provider.SaveHolonAsync(new Holon
            {
                Id = id, Name = name, Description = description, CreatedByAvatarId = owner,
                IsActive = true, IsPublic = false, MetaData = metadata
            }, saveChildren: false);
            Assert.IsFalse(result.IsError, result.Message + result.Exception);
            Assert.AreEqual(id, result.Result.Id);
            return id;
        }

        var explicitLabel = await Seed(actor, "pri%ary", "explicit", 3, null);
        var fallbackLabel = await Seed(actor, "fallback", null, 2, 0);
        var legacyLabel = await Seed(actor, "legacy", null, 1, null);
        var foreign = await Seed(Guid.NewGuid(), "private", "hidden", 4, 1);
        var keys = string.Join(", ", new[] { explicitLabel, fallbackLabel, legacyLabel, foreign }.Select(id => $"'{id:D}'"));
        var sql = "SELECT Id, CASE WHEN CAST(metadata.rank AS INT32) >= 2 AND IsActive THEN COALESCE(Description, Name) "
            + "WHEN CAST(metadata.rank AS INT32) = 1 THEN 'legacy' ELSE 'unknown' END AS Label, "
            + "COALESCE(CAST(metadata.stock AS INT32), CASE WHEN CAST(metadata.rank AS INT32) >= 2 THEN 7 ELSE 8 END) AS Quantity, "
            + "CASE WHEN Name COLLATE OrdinalIgnoreCase LIKE 'PRI!%_RY' ESCAPE '!' AND Name COLLATE Ordinal NOT LIKE 'PRI!%_RY' ESCAPE '!' THEN 'match' WHEN Name NOT ILIKE 'LEG_CY' THEN 'other' ELSE 'legacy' END AS MatchLabel, "
            + "CASE WHEN Description COLLATE OrdinalIgnoreCase NOT LIKE 'other' THEN 'present' ELSE 'absent' END AS DescriptionMatch, "
            + "CASE WHEN CAST(metadata.label AS STRING) NOT ILIKE 'other' THEN 'present' ELSE 'absent' END AS MetadataMatch "
            + $"FROM {adapter.QueryProviderType} WHERE Id IN ({keys}) ORDER BY Id LIMIT 4";
        var compiler = new SqlCompiler();
        var compiled = compiler.Compile(sql);
        Assert.AreEqual("data/query-cql/projection", compiled.Path);
        var request = compiled.Body.Deserialize<Projection>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var intent = CqlCompiler.CompileProjection(request, actor, adapter.QueryProviderType);
        var plan = CosmicProjectionPlanner.Plan(intent, adapter.QueryProviderType,
            new[] { new CosmicProjectionTarget(adapter.QueryProviderType, adapter.QueryCapabilities, adapter.ProjectionCapabilities) });
        Assert.IsFalse(plan.IsError, plan.Message);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var result = await CosmicProjectionExecutor.ExecuteAsync(plan.Result, new[] { adapter });
        timings.Add("typed-sql-computed-query", clock.ElapsedMilliseconds);
        Assert.IsFalse(result.IsError, result.Message + result.Exception);
        var rows = result.Result.Providers.Single().Rows.ToDictionary(row => (Guid)row["Id"]);
        Assert.AreEqual(3, rows.Count);
        Assert.IsFalse(rows.ContainsKey(foreign));
        Assert.AreEqual("explicit", rows[explicitLabel]["Label"]);
        Assert.AreEqual("fallback", rows[fallbackLabel]["Label"]);
        Assert.AreEqual("legacy", rows[legacyLabel]["Label"]);
        Assert.AreEqual(7, rows[explicitLabel]["Quantity"]);
        Assert.AreEqual(0, rows[fallbackLabel]["Quantity"]);
        Assert.AreEqual(8, rows[legacyLabel]["Quantity"]);
        Assert.AreEqual("match", rows[explicitLabel]["MatchLabel"]);
        Assert.AreEqual("other", rows[fallbackLabel]["MatchLabel"]);
        Assert.AreEqual("legacy", rows[legacyLabel]["MatchLabel"]);
        Assert.AreEqual("present", rows[explicitLabel]["DescriptionMatch"]);
        Assert.AreEqual("absent", rows[fallbackLabel]["DescriptionMatch"]);
        Assert.AreEqual("absent", rows[legacyLabel]["DescriptionMatch"]);
        Assert.AreEqual("present", rows[explicitLabel]["MetadataMatch"]);
        Assert.AreEqual("absent", rows[fallbackLabel]["MetadataMatch"]);
        Assert.AreEqual("absent", rows[legacyLabel]["MetadataMatch"]);
        Assert.ThrowsException<ShippingWeb4::NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql.CqlTextException>(() =>
            compiler.Compile($"SELECT CASE WHEN IsActive THEN 1 ELSE 'wrong' END AS Value FROM {adapter.QueryProviderType} LIMIT 1"));
        return new NativeFixtureJourneyProof(4, 4, new Dictionary<string, bool>
        {
            ["multiBranchAndPathValuedCase"] = true, ["nestedTypedCoalesce"] = true,
            ["callerVisibilityPreserved"] = true, ["mismatchedDomainsRefused"] = true,
            ["computedCaseExplicitCollation"] = true, ["computedCaseOrdinalIgnoreCaseLike"] = true, ["computedCaseDistinguishesOrdinalAndIgnoreCase"] = true, ["computedNotILikeExcludesNull"] = true, ["computedNotILikeExcludesMissing"] = true
        });
    }
}
