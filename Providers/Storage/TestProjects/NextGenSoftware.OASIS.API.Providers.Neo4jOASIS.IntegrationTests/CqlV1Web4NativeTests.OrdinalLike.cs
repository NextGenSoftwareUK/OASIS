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
    public Task NativeOrdinalLikeCompilesSqlAndPreservesUnicodeAndAuthorization(string providerName)
        => RunGroupedDistinctNativeFixture(providerName, false, nativeJourney: VerifyOrdinalLike,
            nativeJourneySuffix: "-ordinal-like-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyOrdinalLike(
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
                Id = id, Name = name, CreatedByAvatarId = owner, IsActive = true, IsPublic = false
            }, saveChildren: false);
            Assert.IsFalse(saved.IsError, saved.Message + saved.Exception);
            Assert.AreEqual(id, saved.Result.Id);
            rows.Add(key, id);
        }

        await Seed("emoji", "a😀%_z", actor);
        await Seed("letters", "ab%_z", actor);
        await Seed("case", "a😀%_Z", actor);
        await Seed("interior", "a😀middle%_z", actor);
        await Seed("foreign", "a😺%_z", stranger);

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

        await Query("single-scalar-literal-escapes", "Name LIKE 'a_!%!_z' ESCAPE '!'", "Like", "emoji", "letters");
        await Query("mixed-wildcards", "Name LIKE 'a_%!%!_z' ESCAPE '!'", "Like", "emoji", "letters", "interior");
        await Query("case-and-authorization", "Name NOT LIKE 'a_%!%!_z' ESCAPE '!'", "NotLike", "case");
        return new NativeFixtureJourneyProof(3, 5, new Dictionary<string, bool>
        {
            ["oneUnicodeScalarAndEscapedLiterals"] = true,
            ["interiorWildcardAndBoundPattern"] = true,
            ["strictOrdinalNegationAndForeignRowsRemainHidden"] = true
        });
    }
}
