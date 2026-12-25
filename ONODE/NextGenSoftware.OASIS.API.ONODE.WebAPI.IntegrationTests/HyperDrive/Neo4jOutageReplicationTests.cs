using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using Xunit;
using Neo4jStore = NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.HyperDrive;

/// <summary>Neo4j as the shared second store: it is filled from a MongoDB that already holds records, MongoDB is then
/// stopped, saves and deletes land on Neo4j, and when MongoDB returns both stores are compared.</summary>
[Collection("replica-mongo")]
public sealed class Neo4jOutageReplicationTests
{
    [Fact]
    [Trait("Category", "OutageNeo4j")]
    public async Task Neo4jCarriesSavesAndDeletesThroughAMainStoreOutage()
    {
        string Required(string name) => Environment.GetEnvironmentVariable(name)
            ?? throw new InvalidOperationException(name + " must name a disposable store this test may use.");
        var uri = Required("OASIS_OUTAGE_MONGO");
        var container = Required("OASIS_OUTAGE_MONGO_CONTAINER");
        var mongo = new MongoDBOASIS(uri, "outage_" + Guid.NewGuid().ToString("N"));
        var neo = new Neo4jStore(Required("OASIS_OUTAGE_NEO4J"), "neo4j", Required("OASIS_OUTAGE_NEO4J_PASSWORD"));

        void Docker(string command)
        {
            using var process = Process.Start("docker", command + " " + container);
            process.WaitForExit();
            if (process.ExitCode != 0) throw new InvalidOperationException("docker " + command + " failed.");
        }

        var activated = await mongo.ActivateProviderAsync();
        Assert.False(activated.IsError, activated.Message);
        var activatedNeo = await neo.ActivateProviderAsync();
        Assert.False(activatedNeo.IsError, activatedNeo.Message);
        var settings = new NextGenSoftware.OASIS.API.Core.Configuration.OASISHyperDriveConfig
        {
            ServeFromReplicaInOutage = true, ReplicaCaughtUpWindowSeconds = 3600, ReplicaRefillEnabled = true,
            ReplicaRefillRecordsPerSecond = 50, ReplicaRefillRetrySeconds = 1
        };
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(),
              OASISHyperDriveConfig = settings } };
        ProviderManager Host(params IOASISStorageProvider[] stores)
        {
            var host = new ProviderManager(null, dna);
            foreach (var store in stores) host.RegisterProvider(store);
            var types = stores.Select(store => store.ProviderType).ToList();
            host.IsAutoFailOverEnabled = true;
            host.IsAutoReplicationEnabled = true;
            host.IsAutoLoadBalanceEnabled = false;
            Assert.False(host.SetAndReplaceAutoFailOverListForProviders(types).IsError);
            Assert.False(host.SetAndReplaceAutoReplicationListForProviders(types).IsError);
            return host;
        }
        var actor = Guid.NewGuid();
        NextGenSoftware.OASIS.API.Core.OASISRequestContext.CurrentAvatarId = actor;

        async Task<Holon> Save(HolonManager manager, Holon holon)
        {
            var saved = await manager.SaveHolonAsync(holon, actor);
            Assert.False(saved.IsError, saved.Message);
            return holon;
        }
        async Task<string> Name(IOASISStorageProvider store, Guid id)
        {
            var loaded = (await store.LoadHolonAsync(id, loadChildren: false)).Result;
            return loaded == null || loaded.IsDeleted ? null : loaded.Name;
        }

        // Records written before Neo4j joins, which only a refill can give it.
        var alone = new HolonManager(mongo, dna, Host(mongo));
        var kept = await Save(alone, new Holon { Name = "older than the copy" });
        var removed = await Save(alone, new Holon { Name = "older, deleted in the outage" });

        var providers = Host(mongo, neo);
        var holons = new HolonManager(mongo, dna, providers);
        using var worker = new HolonReplicationDeliveryHostedService(
            new ConsoleWarningLogger<HolonReplicationDeliveryHostedService>(), () => providers, () => true, () => 1);
        worker.RefillSettings = () => settings;
        async Task Deliver()
        {
            await worker.DeliverAsync(CancellationToken.None);
            await worker.RefillIdleAsync();
        }
        async Task Until(Func<Task<bool>> done, string what)
        {
            for (var attempt = 0; attempt < 90; attempt++)
            {
                await Deliver();
                if (await done()) return;
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
            Assert.Fail("Not reached: " + what);
        }
        async Task<bool> CopyComplete()
            => (await neo.ReadCaughtUpMarkAsync(mongo.ProviderType.Value)).Result?.Unfinished.IsComplete == true;

        await Until(async () => await CopyComplete()
            && await Name(neo, kept.Id) == kept.Name && await Name(neo, removed.Id) == removed.Name,
            "Neo4j is refilled and marked complete");
        var edited = await Save(holons, new Holon { Name = "edited in the outage, before" });
        var deleted = await Save(holons, new Holon { Name = "deleted in the outage" });
        await Until(async () => await CopyComplete()
            && await Name(neo, edited.Id) == edited.Name && await Name(neo, deleted.Id) == deleted.Name,
            "a save reaches Neo4j while MongoDB is up");

        Holon during;
        Docker("stop");
        try
        {
            Assert.Equal(kept.Name, (await holons.LoadHolonAsync(kept.Id, loadChildren: false)).Result?.Name);
            during = await Save(holons, new Holon { Name = "saved in the outage" });
            edited.Name = "edited in the outage";
            await Save(holons, edited);
            foreach (var id in new[] { deleted.Id, removed.Id })
            {
                var gone = await holons.DeleteHolonAsync(id, actor, softDelete: false);
                Assert.False(gone.IsError, gone.Message);
            }
            Assert.Equal(during.Name, await Name(neo, during.Id));
        }
        finally { Docker("start"); }

        var client = new MongoClient(uri);
        for (var attempt = 0; ; attempt++)
        {
            try { await client.GetDatabase("admin").ListCollectionNamesAsync(); break; }
            catch when (attempt < 30) { await Task.Delay(2000); }
        }
        var ids = new[] { kept.Id, removed.Id, edited.Id, deleted.Id, during.Id };
        await Until(async () =>
        {
            foreach (var id in ids)
                if (await Name(mongo, id) != await Name(neo, id)) return false;
            return await Name(mongo, during.Id) == during.Name;
        }, "both stores are equal after MongoDB returns");
        Assert.Equal(kept.Name, await Name(mongo, kept.Id));
        Assert.Equal(edited.Name, await Name(mongo, edited.Id));
        Assert.Null(await Name(mongo, removed.Id));
        Assert.Null(await Name(mongo, deleted.Id));
    }
}
