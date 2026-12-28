using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using Xunit;
using Neo4jStore = NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.HyperDrive;

/// <summary>Neo4j as the shared second store, with SQLite files as third stores. Neo4j is filled from a MongoDB that
/// already holds records, fills a SQLite file from itself and passes on the changes it receives. MongoDB is then stopped,
/// saves and deletes land on Neo4j, and when MongoDB returns the stores are compared.</summary>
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
        var folder = Directory.CreateTempSubdirectory("outage-neo4j-");
        SQLLiteDBOASIS SqliteFile(string name)
            => new($"Data Source={Path.Combine(folder.FullName, name)};Pooling=False");
        var file = SqliteFile("third.db");
        var lateFile = SqliteFile("late.db");
        foreach (var store in new[] { file, lateFile })
        {
            var opened = await store.ActivateProviderAsync();
            Assert.False(opened.IsError, opened.Message);
        }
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
        // A host with Neo4j and a SQLite file but no MongoDB: the file is known to Neo4j alone, so only Neo4j can fill
        // it and pass changes on to it.
        var fileHost = Host(neo, file);
        using var fileWorker = new HolonReplicationDeliveryHostedService(
            new ConsoleWarningLogger<HolonReplicationDeliveryHostedService>(), () => fileHost, () => true, () => 1);
        fileWorker.RefillSettings = () => settings;
        var lateHost = Host(neo, lateFile);
        using var lateWorker = new HolonReplicationDeliveryHostedService(
            new ConsoleWarningLogger<HolonReplicationDeliveryHostedService>(), () => lateHost, () => true, () => 1);
        lateWorker.RefillSettings = () => settings;
        async Task DeliverOn(HolonReplicationDeliveryHostedService host)
        {
            await host.DeliverAsync(CancellationToken.None);
            await host.RefillIdleAsync();
        }
        async Task Deliver() => await DeliverOn(worker);
        async Task Until(Func<Task<bool>> done, string what, params HolonReplicationDeliveryHostedService[] others)
        {
            for (var attempt = 0; attempt < 90; attempt++)
            {
                await Deliver();
                foreach (var other in others) await DeliverOn(other);
                if (await done()) return;
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
            Assert.Fail("Not reached: " + what);
        }
        async Task<bool> CopyComplete()
            => (await neo.ReadCaughtUpMarkAsync(mongo.ProviderType.Value)).Result?.Unfinished.IsComplete == true;
        async Task<bool> Filled(SQLLiteDBOASIS store)
            => (await store.ReadCaughtUpMarkAsync(neo.ProviderType.Value)).Result?.Unfinished.IsComplete == true;

        await Until(async () => await CopyComplete()
            && await Name(neo, kept.Id) == kept.Name && await Name(neo, removed.Id) == removed.Name,
            "Neo4j is refilled and marked complete");
        await Until(async () => await Filled(file)
            && await Name(file, kept.Id) == kept.Name && await Name(file, removed.Id) == removed.Name,
            "the SQLite file is filled from Neo4j", fileWorker);

        var edited = await Save(holons, new Holon { Name = "edited in the outage, before" });
        var deleted = await Save(holons, new Holon { Name = "deleted in the outage" });
        await Until(async () => await CopyComplete()
            && await Name(neo, edited.Id) == edited.Name && await Name(neo, deleted.Id) == deleted.Name,
            "a save reaches Neo4j while MongoDB is up");
        await Until(async () => await Name(file, edited.Id) == edited.Name && await Name(file, deleted.Id) == deleted.Name,
            "Neo4j passes a save it received on to the SQLite file", fileWorker);
        var dropped = await Save(holons, new Holon { Name = "deleted while MongoDB is up" });
        await Until(async () => await Name(file, dropped.Id) == dropped.Name, "the record reaches the file", fileWorker);
        var droppedResult = await holons.DeleteHolonAsync(dropped.Id, actor, softDelete: false);
        Assert.False(droppedResult.IsError, droppedResult.Message);
        await Until(async () => await Name(file, dropped.Id) == null && await Name(neo, dropped.Id) == null,
            "Neo4j passes a delete it received on to the SQLite file", fileWorker);

        // Writes in the outage are queued from Neo4j for MongoDB and for the file.
        var all = new HolonManager(mongo, dna, Host(mongo, neo, file));

        Holon during;
        Docker("stop");
        try
        {
            // A refusal has to say why, or a failure here cannot be diagnosed from the run.
            var read = await all.LoadHolonAsync(kept.Id, loadChildren: false);
            Assert.True(kept.Name == read.Result?.Name, $"Read with MongoDB down returned '{read.Result?.Name}': "
                + $"{read.Message} | {string.Join(" | ", read.InnerMessages)}");
            during = await Save(all, new Holon { Name = "saved in the outage" });
            edited.Name = "edited in the outage";
            await Save(all, edited);
            foreach (var id in new[] { deleted.Id, removed.Id })
            {
                var gone = await all.DeleteHolonAsync(id, actor, softDelete: false);
                Assert.False(gone.IsError, gone.Message);
            }
            Assert.Equal(during.Name, await Name(neo, during.Id));
            // A file registered now can only be filled by Neo4j.
            for (var attempt = 0; ; attempt++)
            {
                await DeliverOn(lateWorker);
                if (await Filled(lateFile) && await Name(lateFile, during.Id) == during.Name
                    && await Name(lateFile, edited.Id) == edited.Name) break;
                Assert.True(attempt < 90, "Not reached: a file registered in the outage is filled from Neo4j");
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
            Assert.Null(await Name(lateFile, deleted.Id));
        }
        finally { Docker("start"); }

        var client = new MongoClient(uri);
        for (var attempt = 0; ; attempt++)
        {
            try { await client.GetDatabase("admin").ListCollectionNamesAsync(); break; }
            catch when (attempt < 30) { await Task.Delay(2000); }
        }
        var ids = new[] { kept.Id, removed.Id, edited.Id, deleted.Id, during.Id, dropped.Id };
        await Until(async () =>
        {
            foreach (var id in ids)
                if (await Name(mongo, id) != await Name(neo, id) || await Name(neo, id) != await Name(file, id)) return false;
            return await Name(mongo, during.Id) == during.Name;
        }, "the stores are equal after MongoDB returns", fileWorker);
        Assert.Equal(kept.Name, await Name(mongo, kept.Id));
        Assert.Equal(edited.Name, await Name(mongo, edited.Id));
        Assert.Null(await Name(mongo, removed.Id));
        Assert.Null(await Name(mongo, deleted.Id));
    }
}
