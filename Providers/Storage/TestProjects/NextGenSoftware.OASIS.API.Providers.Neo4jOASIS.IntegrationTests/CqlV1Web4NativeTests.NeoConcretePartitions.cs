using Microsoft.VisualStudio.TestTools.UnitTesting;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NeoProvider = NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    [TestMethod]
    public Task NativeNeoConcretePartitionsPreserveGlobalIdentityAndBaseQueries()
        => RunGroupedDistinctNativeFixture("Neo4jOASIS", false,
            nativeJourneySuffix: "-concrete-partitions-native.json", nativeJourney: VerifyNeoConcretePartitionsAsync);

    private static async Task<NativeFixtureJourneyProof> VerifyNeoConcretePartitionsAsync(
        IOASISStorageProvider provider, List<Guid> owned, Dictionary<string, long> timings)
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        ((NeoProvider)provider).IsVersionControlEnabled = true;
        using var driver = GraphDatabase.Driver("bolt://127.0.0.1:17687",
            AuthTokens.Basic("neo4j", "oasis-local-test-only"));
        await using var session = driver.AsyncSession(options => options.WithDefaultAccessMode(AccessMode.Read));
        return await VerifyConcretePartitions(provider, owned, timings,
            (model, count, textId, flagId) => VerifyNeoPhysicalPartitionsAsync(session, model, count, textId, flagId),
            async parentId =>
            {
                owned.Add(parentId);
                var saved = await provider.SaveHolonAsync(new Holon
                {
                    Id = parentId,
                    Name = "concrete-lifecycle-parent",
                    IsActive = true
                }, saveChildren: false);
                Assert.IsFalse(saved.IsError, saved.Message + saved.Exception);
                Assert.IsTrue(saved.IsSaved);
            }, (actor, holon) => VerifyNeoConcreteDeleteRecoveryAsync(provider, actor, holon));
    }

    private static async Task VerifyNeoConcreteDeleteRecoveryAsync(IOASISStorageProvider provider, Guid actor, IHolon holon)
    {
        var authority = ((ICosmicQueryStorageProvider)provider).QueryProviderType;
        var revision = CosmicConcurrency.GetProviderRevisionId(holon, authority);
        var write = new ConditionalHolonWrite(Guid.NewGuid(), actor, authority, new[] { new HolonWriteCondition(holon.Id, revision) });
        var request = new ConditionalHolonWriteRequest(write, ConditionalHolonOperation.HardDelete,
            new[] { holon }, saveChildren: false);
        var conditional = (IConditionalHolonStorageProvider)provider;
        var recovery = (IConditionalHolonWriteRecoveryStorageProvider)provider;
        var original = await conditional.ExecuteConditionalHolonWriteAsync(request);
        Assert.IsFalse(original.IsError, original.Message + original.Exception);
        Assert.IsTrue(original.IsDeleted);
        var outcome = await recovery.ReadConditionalHolonWriteOutcomeAsync(request);
        Assert.IsFalse(outcome.IsError, outcome.Message + outcome.Exception);
        Assert.AreEqual(ConditionalHolonReceiptState.Committed, outcome.Result.ReceiptState);
        Assert.AreEqual(write.OperationId, outcome.Result.OperationId);
        var replayed = await conditional.ExecuteConditionalHolonWriteAsync(request);
        Assert.IsFalse(replayed.IsError, replayed.Message + replayed.Exception);
        Assert.IsTrue(replayed.IsDeleted);
        Assert.AreEqual(holon.Id, replayed.Result.Single().Id);
    }

    private static async Task<bool> VerifyNeoPhysicalPartitionsAsync(IAsyncSession session, CosmicModel model,
        int count, Guid textId, Guid flagId)
        {
            using var transaction = await session.BeginTransactionAsync(options => options.WithTimeout(TimeSpan.FromSeconds(30)));
            var manifest = model.ConcreteTypeHierarchies.Single().Manifest;
            var expected = count == 2 ? new[] { textId, flagId } : new[] { flagId };
            var ids = new[] { textId.ToString("D"), flagId.ToString("D") };
            var parameters = new { ids, partitions = manifest.Partitions.Select(partition => partition.Name).ToArray() };
            var locatorCursor = await transaction.RunAsync(
                "MATCH (g:Holon) WHERE g.Id IN $ids RETURN g.Id AS id, g.SnapshotJson IS NULL AS minimal",
                parameters);
            var locators = await locatorCursor.ToListAsync();
            CollectionAssert.AreEquivalent(expected, locators.Select(row => Guid.Parse(row["id"].As<string>())).ToArray());
            Assert.IsTrue(locators.All(row => row["minimal"].As<bool>()));

            var payloadCursor = await transaction.RunAsync(
                "MATCH (v) WHERE v.Id IN $ids AND any(label IN labels(v) WHERE label IN $partitions) "
                + "OPTIONAL MATCH (g:Holon)-[link:HAS_CONCRETE_PAYLOAD]->(v) "
                + "RETURN v.Id AS id, labels(v) AS labels, g.ConcretePartition AS partition, "
                + "coalesce(g.Id = v.Id AND g.ProviderRevisionId = v.ProviderRevisionId "
                + "AND g.ConcreteRoute = v.ConcreteRoute AND link.RouteFingerprint = v.ConcreteRoute "
                + "AND v.SnapshotJson IS NOT NULL, false) AS bound",
                parameters);
            var payloads = await payloadCursor.ToListAsync();
            CollectionAssert.AreEquivalent(expected, payloads.Select(row => Guid.Parse(row["id"].As<string>())).ToArray());
            foreach (var row in payloads)
            {
                Assert.IsTrue(row["bound"].As<bool>());
                var discriminator = row["id"].As<string>() == flagId.ToString("D") ? "flag" : "text";
                var label = manifest.Partitions.Single(partition => partition.DiscriminatorValue == discriminator).Name;
                Assert.AreEqual(label, row["partition"].As<string>());
                CollectionAssert.Contains(row["labels"].As<List<string>>(), label);
            }
            await transaction.RollbackAsync();
            return true;
        }
}
