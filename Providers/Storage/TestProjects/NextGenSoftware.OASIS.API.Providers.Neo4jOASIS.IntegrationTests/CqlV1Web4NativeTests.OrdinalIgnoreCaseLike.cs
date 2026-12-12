extern alias ShippingWeb4;

using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using Wire = ShippingWeb4::NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data;
using CqlCompiler = ShippingWeb4::NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql.CqlV1Compiler;
using SqlCompiler = ShippingWeb4::NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql.CqlTextCompiler;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    [DataTestMethod]
    [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeOrdinalIgnoreCaseLikeCompilesSqlAndPreservesUnicodeAndAuthorization(string providerName)
        => RunGroupedDistinctNativeFixture(providerName, false, nativeJourney: VerifyOrdinalIgnoreCaseLike,
            nativeJourneySuffix: "-ordinal-ignore-case-like-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyOrdinalIgnoreCaseLike(
        IOASISStorageProvider provider, List<Guid> owned, Dictionary<string, long> timings)
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var adapter = (ICosmicQueryStorageProvider)provider;
        var authority = adapter.QueryProviderType;
        var actor = Guid.NewGuid();
        var stranger = Guid.NewGuid();
        var rows = new Dictionary<string, Guid>();
        async Task Seed(string key, string name, Guid owner)
        {
            var id = Guid.NewGuid();
            owned.Add(id);
            var saved = await provider.SaveHolonAsync(new Holon
            {
                Id = id, Name = "ordinal ignore-case fixture", CreatedByAvatarId = owner, IsActive = true, IsPublic = false,
                MetaData = name == null ? new() : new() { ["label"] = name }
            }, saveChildren: false);
            Assert.IsFalse(saved.IsError, saved.Message + saved.Exception);
            Assert.AreEqual(id, saved.Result.Id);
            rows.Add(key, id);
        }

        await Seed("lower", "café𐐨%", actor);
        await Seed("upper", "CAFÉ𐐀%", actor);
        await Seed("differentAccent", "cafè𐐨%", actor);
        await Seed("decomposed", "cafe\u0301𐐨%", actor);
        await Seed("missing", null, actor);
        await Seed("foreign", "café𐐨%", stranger);

        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        json.Converters.Add(new JsonStringEnumConverter());
        var compiler = new SqlCompiler();
        async Task Query(string name, string sqlWhere, string expectedOperator, params string[] keys)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var compiled = compiler.Compile($"SELECT * FROM {authority} WHERE {sqlWhere} LIMIT 10");
            Assert.AreEqual("data/query-cql", compiled.Path);
            var request = compiled.Body.Deserialize<Wire.CqlV1Request>(json);
            Assert.IsNotNull(request);
            Assert.AreEqual(expectedOperator, request.Filters.Single().Operator.ToString());
            request.Filters = request.Filters.Append(new Wire.CqlV1Filter
            {
                Field = "Id", Operator = Wire.CqlV1Operator.In,
                Value = JsonSerializer.SerializeToElement(rows.Values.ToArray())
            }).ToArray();

            var query = CqlCompiler.Compile(request, actor, authority);
            var plan = CosmicQueryPlanner.Plan(query, authority,
                new[] { new CosmicQueryTarget(authority, adapter.QueryCapabilities) });
            Assert.IsFalse(plan.IsError, plan.Message);
            var observed = await CosmicQueryExecutor.ExecuteAsync(plan.Result, new[] { adapter });
            Assert.IsFalse(observed.IsError, observed.Message + observed.Exception);
            CollectionAssert.AreEquivalent(keys.Select(key => rows[key]).ToArray(),
                observed.Result.Providers.Single().Rows.Select(row => row.Id).ToArray());
            timings.Add(name, timer.ElapsedMilliseconds);
        }

        await Query("supplementary-and-accented-folding", "metadata.label ILIKE 'CAFÉ𐐀!%' ESCAPE '!'", "Like", "lower", "upper");
        await Query("no-accent-normalization-or-missing-negation", "metadata.label NOT ILIKE 'CAFÉ_!%' ESCAPE '!'", "NotLike",
            "differentAccent", "decomposed");
        await Query("ordinal-sensitive-unchanged", "metadata.label LIKE 'CAFÉ%𐐀!%' ESCAPE '!'", "Like", "upper");
        return new NativeFixtureJourneyProof(3, 6, new Dictionary<string, bool>
        {
            ["supplementaryAndAccentedCaseEquivalence"] = true,
            ["negationExcludesMissingAndDoesNotNormalize"] = true,
            ["ordinalComparisonAndAuthorizationPreserved"] = true
        });
    }
}
