using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.HyperDrive;

/// <summary>Stage 1 of the two-way replication design: MongoDB is stopped mid-run, saves and deletes carry on, and when
/// it returns both stores are compared. Every step is reported; the test fails until all of them pass.
/// Neo4j and the avatar sign-in steps join in later stages.</summary>
public sealed class OutageReplicationTests
{
    [Fact]
    [Trait("Category", "Outage")]
    public async Task SavesAndDeletesSurviveAMainStoreOutage()
    {
        var uri = Environment.GetEnvironmentVariable("OASIS_OUTAGE_MONGO")
            ?? throw new InvalidOperationException("OASIS_OUTAGE_MONGO must name a disposable MongoDB replica set.");
        var container = Environment.GetEnvironmentVariable("OASIS_OUTAGE_MONGO_CONTAINER")
            ?? throw new InvalidOperationException("OASIS_OUTAGE_MONGO_CONTAINER must name the container this test stops.");
        var database = "outage_" + Guid.NewGuid().ToString("N");
        var folder = Directory.CreateTempSubdirectory("outage-");
        var mongo = new MongoDBOASIS(uri, database);
        var sqlite = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "second.db")};Pooling=False");
        var steps = new List<(string Name, string Failure)>();

        void Docker(string command)
        {
            using var process = Process.Start("docker", command + " " + container);
            process.WaitForExit();
            if (process.ExitCode != 0) throw new InvalidOperationException("docker " + command + " failed.");
        }

        try
        {
            Assert.False((await mongo.ActivateProviderAsync()).IsError);
            Assert.False((await sqlite.ActivateProviderAsync()).IsError);
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings() } };
            var providers = new ProviderManager(null, dna);
            providers.RegisterProvider(mongo);
            providers.RegisterProvider(sqlite);
            var both = new[] { mongo.ProviderType, sqlite.ProviderType };
            providers.IsAutoFailOverEnabled = true;
            providers.IsAutoReplicationEnabled = true;
            providers.IsAutoLoadBalanceEnabled = false;
            Assert.False(providers.SetAndReplaceAutoFailOverListForProviders(both.ToList()).IsError);
            Assert.False(providers.SetAndReplaceAutoReplicationListForProviders(both.ToList()).IsError);
            var holons = new HolonManager(mongo, dna, providers);
            var actor = Guid.NewGuid();

            async Task Deliver()
            {
                using var worker = new HolonReplicationDeliveryHostedService(
                    NullLogger<HolonReplicationDeliveryHostedService>.Instance, () => providers, () => true, () => 1);
                await worker.DeliverAsync(CancellationToken.None);
            }
            async Task Step(string name, Func<Task> check)
            {
                try
                {
                    var running = check();
                    if (await Task.WhenAny(running, Task.Delay(TimeSpan.FromSeconds(90))) != running)
                        throw new TimeoutException("No answer in 90 seconds.");
                    await running;
                    steps.Add((name, null));
                }
                catch (Exception error) { steps.Add((name, error.Message.Split('\n')[0])); }
            }
            async Task<Holon> Save(string name)
            {
                var holon = new Holon { Id = Guid.NewGuid(), Name = name };
                var saved = await holons.SaveHolonAsync(holon, actor);
                Assert.False(saved.IsError, saved.Message);
                return holon;
            }
            async Task Delete(Guid id)
            {
                var deleted = await holons.DeleteHolonAsync(id, actor, softDelete: false);
                Assert.False(deleted.IsError, deleted.Message);
            }
            async Task<string> Name(NextGenSoftware.OASIS.API.Core.Interfaces.IOASISStorageProvider store, Guid id)
                => (await store.LoadHolonAsync(id, loadChildren: false)).Result?.Name;

            Holon before = null, toDelete = null, during = null;
            await Step("save reaches SQLite while MongoDB is up", async () =>
            {
                before = await Save("before the outage"); toDelete = await Save("deleted in the outage");
                await Deliver();
                Assert.Equal(before.Name, await Name(sqlite, before.Id));
                Assert.Equal(toDelete.Name, await Name(sqlite, toDelete.Id));
            });

            await Step("SQLite can queue for MongoDB and is marked caught up", async () =>
            {
                var storage = (await sqlite.CaptureStorageIdentityAsync()).Result;
                var catalogue = (NextGenSoftware.OASIS.API.Core.Interfaces.IHolonReplicationDestinationCatalogue)
                    sqlite.GetBoundHolonReplicationOutbox(storage).Result;
                Assert.NotNull((await catalogue.ReadDestinationBindingAsync(mongo.ProviderType.Value)).Result);
                var mark = (await sqlite.ReadCaughtUpMarkAsync(mongo.ProviderType.Value)).Result;
                Assert.NotNull(mark);
                Assert.Equal(storage.BindingFingerprint, mark.TargetBinding);
                Assert.InRange(mark.ConfirmedAtUtc, DateTime.UtcNow.AddMinutes(-2), DateTime.UtcNow);
            });

            Docker("stop");
            await Step("save succeeds while MongoDB is down", async () => during = await Save("saved in the outage"));
            await Step("delete succeeds while MongoDB is down", () => Delete(toDelete.Id));
            await Step("read succeeds while MongoDB is down", async () =>
            {
                var loaded = await holons.LoadHolonAsync(before.Id, loadChildren: false);
                Assert.Equal(before.Name, loaded.Result?.Name);
            });
            Docker("start");
            await Step("MongoDB returns", async () =>
            {
                var client = new MongoClient(uri);
                for (var attempt = 0; ; attempt++)
                {
                    try { await client.GetDatabase(database).ListCollectionNamesAsync(); return; }
                    catch when (attempt < 30) { await Task.Delay(2000); }
                }
            });
            await Step("delivery runs after the outage", async () => { await Deliver(); await Deliver(); });
            await Step("outage save is copied to MongoDB", async () => Assert.Equal(during.Name, await Name(mongo, during.Id)));
            await Step("outage delete reaches MongoDB", async () => Assert.Null(await Name(mongo, toDelete.Id)));
            await Step("outage delete stays deleted on SQLite", async () => Assert.Null(await Name(sqlite, toDelete.Id)));
            await Step("both stores hold the same records", async () =>
            {
                foreach (var record in new[] { before, toDelete, during })
                    Assert.Equal(await Name(mongo, record.Id), await Name(sqlite, record.Id));
            });

            var passed = steps.Count(step => step.Failure == null);
            foreach (var step in steps)
                Console.WriteLine($"OUTAGE|{(step.Failure == null ? "PASS" : "FAIL")}|{step.Name}|{step.Failure}");
            Console.WriteLine($"OUTAGE|TOTAL|{passed}/{steps.Count}");
            Assert.True(passed == steps.Count, $"{passed}/{steps.Count} outage steps pass: "
                + string.Join("; ", steps.Where(step => step.Failure != null).Select(step => step.Name)));
        }
        finally
        {
            await sqlite.DeActivateProviderAsync();
            folder.Delete(true);
            try { await new MongoClient(uri).DropDatabaseAsync(database); } catch (MongoException) { }
        }
    }
}
