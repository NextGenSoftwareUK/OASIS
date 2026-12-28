using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.IntegrationTests;

public sealed partial class MongoNativeMetadataQueryTests
{
    [TestMethod]
    public Task NativeMongoInheritedReadsFollowOnlyRealParents() =>
        RunOnOwnedMongoAsync(VerifyInheritedReadsAsync, replicaSet: true);

    private static async Task VerifyInheritedReadsAsync(string connection)
    {
        var provider = new MongoDBOASIS(connection, "oasis_inherited_reads");
        try
        {
            var active = await provider.ActivateProviderAsync();
            Assert.IsFalse(active.IsError, active.Message);
            var actor = Guid.NewGuid();
            var owner = Guid.NewGuid();
            var expected = new HashSet<Guid>();

            async Task<Guid> Add(Guid parent, Guid creator, bool visible, bool inherit = false)
            {
                var holon = new Holon { Id = Guid.NewGuid(), Name = "n", ParentHolonId = parent, CreatedByAvatarId = creator };
                if (inherit) holon.MetaData[HolonReadIndex.InheritKeyFor(actor)] = "true";
                var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
                Assert.IsFalse(saved.IsError, saved.Message);
                if (visible) expected.Add(holon.Id);
                return holon.Id;
            }

            // A holon stored under an avatar's id grants nothing on that avatar's holons or their children.
            var held = await Add(Guid.NewGuid(), actor, true, inherit: true);
            var top = await Add(held, held, false);
            await Add(top, held, false);
            // A real shared parent still does.
            var shared = await Add(owner, owner, true, inherit: true);
            var child = await Add(shared, owner, true);
            await Add(child, owner, true);

            var access = CosmicQueryReadAccess.OwnerPublicOrShared(actor, Array.Empty<Guid>(), includeInherited: true);
            Assert.IsFalse(access.IsError, access.Message);
            var query = CosmicQuery<Holon>.Create().WithReadAccess(access.Result).Result;
            var plan = CosmicQueryPlanner.Plan(query, ProviderType.MongoDBOASIS,
                new[] { new CosmicQueryTarget(ProviderType.MongoDBOASIS, MongoDBOASIS.CqlCapabilities) });
            Assert.IsFalse(plan.IsError, plan.Message);
            var rows = await provider.ExecuteCosmicQueryAsync(plan.Result);
            Assert.IsFalse(rows.IsError, rows.Message);
            CollectionAssert.AreEquivalent(expected.ToList(), rows.Result.Select(h => h.Id).ToList());
        }
        finally
        {
            await provider.DeActivateProviderAsync();
        }
    }
}
