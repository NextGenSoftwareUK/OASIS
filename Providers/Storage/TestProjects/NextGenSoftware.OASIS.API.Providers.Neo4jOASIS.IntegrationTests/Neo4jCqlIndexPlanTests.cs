using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using Provider = NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

/// <summary>PROFILEs the source Cypher each CQL query compiles to, with and without its seek clause.</summary>
[TestClass]
[DoNotParallelize]
public sealed class Neo4jCqlIndexPlanTests
{
    private const int Noise = 200;

    [TestMethod]
    public async Task CqlSourceStartsFromAnIndexSeek()
    {
        const string uri = "bolt://127.0.0.1:17687";
        Assert.AreEqual(uri, Environment.GetEnvironmentVariable("OASIS_OWNED_NEO4J_URI"));
        using var driver = GraphDatabase.Driver(uri, AuthTokens.Basic("neo4j", "oasis-local-test-only"));
        await using var session = driver.AsyncSession();
        var provider = new Provider(uri, "neo4j", "oasis-local-test-only");
        var ids = new List<string>();
        try
        {
            var active = await provider.ActivateProviderAsync();
            Assert.IsFalse(active.IsError, active.Message);
            async Task<Holon> Save(Holon holon)
            {
                ids.Add(holon.Id.ToString());
                var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
                Assert.IsFalse(saved.IsError, saved.Message);
                return holon;
            }
            var owner = Guid.NewGuid();
            for (var index = 0; index < Noise; index++)
                await Save(new Holon { Id = Guid.NewGuid(), Name = "noise", ParentHolonId = Guid.NewGuid(), CreatedByAvatarId = Guid.NewGuid() });
            var parent = await Save(new Holon { Id = Guid.NewGuid(), Name = "parent", HolonType = HolonType.Mission, CreatedByAvatarId = owner });
            var child = await Save(new Holon { Id = Guid.NewGuid(), Name = "child", HolonType = HolonType.Quest, ParentHolonId = parent.Id, CreatedByAvatarId = owner });
            await (await session.RunAsync("CALL db.awaitIndexes()")).ConsumeAsync();
            var parentId = parent.Id;

            async Task<(long Hits, List<string> Operators)> Profile(string cypher, IReadOnlyDictionary<string, object> parameters)
            {
                var cursor = await session.RunAsync("PROFILE " + cypher, parameters.ToDictionary(pair => pair.Key, pair => pair.Value));
                var summary = await cursor.ConsumeAsync();
                var operators = new List<string>(); long hits = 0;
                void Walk(IProfiledPlan plan)
                {
                    operators.Add(plan.OperatorType); hits += plan.DbHits;
                    foreach (var next in plan.Children) Walk(next);
                }
                Walk(summary.Profile);
                return (hits, operators);
            }

            async Task Check(string name, Common.OASISResult<CosmicQuery<Holon>> built, string seekOperator, params Guid[] expected)
            {
                Assert.IsFalse(built.IsError, built.Message);
                var plan = CosmicQueryPlanner.Plan(built.Result, ProviderType.Neo4jOASIS,
                    new[] { new CosmicQueryTarget(ProviderType.Neo4jOASIS, Provider.CqlCapabilities) });
                Assert.IsFalse(plan.IsError, plan.Message);
                var read = await provider.ExecuteCosmicQueryAsync(plan.Result);
                Assert.IsFalse(read.IsError, read.Message + read.Exception);
                CollectionAssert.AreEquivalent(expected, read.Result.Select(row => row.Id).ToArray(), name);

                var compiled = typeof(Provider).GetMethod("CompileCqlSource", BindingFlags.NonPublic | BindingFlags.Static)!
                    .MakeGenericMethod(typeof(Holon)).Invoke(null, new object?[] { built.Result, null, false })!;
                object Member(object owner_, string member)
                {
                    const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                    return owner_.GetType().GetProperty(member, any)?.GetValue(owner_) ?? owner_.GetType().GetField(member, any)!.GetValue(owner_)!;
                }
                var source = (string)Member(compiled, "Source") + "RETURN count(h)";
                var parameters = (Dictionary<string, object>)Member(Member(compiled, "Translator"), "Parameters");
                var after = await Profile(source, parameters);
                var start = source.IndexOf("/*COSMIC_SEEK*/", StringComparison.Ordinal);
                var end = source.IndexOf("/*END_SEEK*/", StringComparison.Ordinal);
                Assert.IsTrue(start >= 0 && end > start, name + ": no seek clause was compiled.");
                var before = await Profile(source.Remove(start, end + "/*END_SEEK*/".Length - start), parameters);
                Console.WriteLine($"CQL_PLAN|Neo4jOASIS|{name}|dbHitsBefore={before.Hits}|dbHitsAfter={after.Hits}|holons={ids.Count}|{string.Join(",", after.Operators)}");
                Assert.IsTrue(after.Operators.Any(item => item.Contains(seekOperator, StringComparison.Ordinal)), name);
                Assert.IsTrue(after.Hits * 5 < before.Hits, $"{name}: {after.Hits} db hits against {before.Hits} without the seek.");
            }

            await Check("id", CosmicQuery<Holon>.Create().Where(h => h.Id == parentId), "IndexSeek", parent.Id);
            await Check("parent", CosmicQuery<Holon>.Create().Where(h => h.ParentHolonId == parentId), "RelationshipIndexSeek", child.Id);
            await Check("owner", CosmicQuery<Holon>.Create().Where(h => h.CreatedByAvatarId == owner), "RelationshipIndexSeek", parent.Id, child.Id);
            await Check("type", CosmicQuery<Holon>.Create().Where(h => h.HolonType == HolonType.Quest), "RelationshipIndexSeek", child.Id);
        }
        finally
        {
            await provider.DeActivateProviderAsync();
            await (await session.RunAsync("MATCH (h:Holon) WHERE h.Id IN $ids DETACH DELETE h", new { ids })).ConsumeAsync();
        }
    }
}
