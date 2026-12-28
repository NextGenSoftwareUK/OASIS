using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Provider = NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

[TestClass]
public class Neo4jHolonBatchReadTests
{
    [TestMethod]
    public async Task SeveralHolonsAreReadByIdAndByParentInOneQuery()
    {
        const string uri = "bolt://127.0.0.1:17687";
        Assert.AreEqual(uri, Environment.GetEnvironmentVariable("OASIS_OWNED_NEO4J_URI"));
        var provider = new Provider(uri, "neo4j", "oasis-local-test-only");
        var active = await provider.ActivateProviderAsync();
        Assert.IsFalse(active.IsError, active.Message);
        try
        {
            Guid reader = Guid.NewGuid(), owner = Guid.NewGuid(), absent = Guid.NewGuid();
            var parent = new Holon { Id = Guid.NewGuid(), Name = "parent", CreatedByAvatarId = reader };
            var child = new Holon { Id = Guid.NewGuid(), Name = "child", CreatedByAvatarId = reader, ParentHolonId = parent.Id, HolonType = HolonType.Zome };
            var other = new Holon { Id = Guid.NewGuid(), Name = "other", CreatedByAvatarId = owner };
            foreach (var holon in new[] { parent, child, other })
            {
                var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
                Assert.IsFalse(saved.IsError, saved.Message);
            }

            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings() } };
            dna.OASIS.SubscriptionConfig.PlanType = "Gold";
            var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
            providers.RegisterProvider(provider);
            var manager = new HolonManager(provider, dna, providers);
            var loaded = await manager.LoadHolonsByIdsAsync(new[] { child.Id, absent, other.Id, parent.Id }, reader);
            Assert.IsFalse(loaded.IsError, loaded.Message);
            CollectionAssert.AreEqual(new[] { child.Id, parent.Id }, loaded.Result.Holons.Select(holon => holon.Id).ToArray());
            CollectionAssert.AreEqual(new[] { absent }, loaded.Result.MissingIds.ToArray());
            CollectionAssert.AreEqual(new[] { other.Id }, loaded.Result.RefusedIds.ToArray());

            var batch = (IOASISBatchHolonReader)provider;
            var byIds = await batch.LoadHolonsByIdsAsync(new[] { child.Id, absent, other.Id });
            Assert.IsFalse(byIds.IsError, byIds.Message);
            CollectionAssert.AreEquivalent(new[] { "child", "other" }, byIds.Result.Select(holon => holon.Name).ToArray());
            var children = await batch.LoadHolonsForParentsAsync(new[] { parent.Id, other.Id }, HolonType.All);
            Assert.IsFalse(children.IsError, children.Message);
            Assert.AreEqual(child.Id, children.Result.Single().Id);
            var otherType = await batch.LoadHolonsForParentsAsync(new[] { parent.Id }, HolonType.Quest);
            Assert.IsFalse(otherType.IsError, otherType.Message);
            Assert.AreEqual(0, otherType.Result.Count());
        }
        finally { await provider.DeActivateProviderAsync(); }
    }
}
