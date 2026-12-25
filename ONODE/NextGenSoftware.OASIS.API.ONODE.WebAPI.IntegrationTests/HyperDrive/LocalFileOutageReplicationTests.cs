using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.HyperDrive;

/// <summary>MongoDB is stopped mid-run, saves and deletes carry on in LocalFile, and when it returns both stores are
/// compared.</summary>
[Collection("replica-mongo")]
public sealed class LocalFileOutageReplicationTests
{
    [Fact]
    [Trait("Category", "OutageLocalFile")]
    public async Task SavesAndDeletesInLocalFileSurviveAMainStoreOutage()
    {
        var uri = Environment.GetEnvironmentVariable("OASIS_OUTAGE_MONGO")
            ?? throw new InvalidOperationException("OASIS_OUTAGE_MONGO must name a disposable MongoDB replica set.");
        var container = Environment.GetEnvironmentVariable("OASIS_OUTAGE_MONGO_CONTAINER")
            ?? throw new InvalidOperationException("OASIS_OUTAGE_MONGO_CONTAINER must name the container this test stops.");
        var database = "localfile_" + Guid.NewGuid().ToString("N");
        var folder = Directory.CreateTempSubdirectory("outage-localfile-");
        var mongo = new MongoDBOASIS(uri, database);
        var files = new LocalFileOASIS(storageDirectory: folder.FullName);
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
            Assert.False((await files.ActivateProviderAsync()).IsError);
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(),
                  OASISHyperDriveConfig = new NextGenSoftware.OASIS.API.Core.Configuration.OASISHyperDriveConfig
                      { ServeFromReplicaInOutage = true, ReplicaCaughtUpWindowSeconds = 3600 } } };
            var providers = new ProviderManager(null, dna);
            providers.RegisterProvider(mongo);
            providers.RegisterProvider(files);
            var both = new[] { mongo.ProviderType, files.ProviderType };
            providers.IsAutoFailOverEnabled = true;
            providers.IsAutoReplicationEnabled = true;
            providers.IsAutoLoadBalanceEnabled = false;
            Assert.False(providers.SetAndReplaceAutoFailOverListForProviders(both.ToList()).IsError);
            Assert.False(providers.SetAndReplaceAutoReplicationListForProviders(both.ToList()).IsError);
            var holons = new HolonManager(mongo, dna, providers);
            var actor = Guid.NewGuid();
            NextGenSoftware.OASIS.API.Core.OASISRequestContext.CurrentAvatarId = actor;

            async Task Deliver()
            {
                using var worker = new HolonReplicationDeliveryHostedService(
                    new ConsoleWarningLogger<HolonReplicationDeliveryHostedService>(), () => providers, () => true, () => 1);
                await worker.DeliverAsync(CancellationToken.None);
            }
            async Task Step(string name, Func<Task> check)
            {
                try
                {
                    await check().WaitAsync(TimeSpan.FromMinutes(5));
                    steps.Add((name, null));
                }
                catch (Exception error) { steps.Add((name, error.Message.Split('\n')[0])); }
            }
            async Task<Holon> Save(string name)
            {
                var holon = new Holon { Name = name };
                var saved = await holons.SaveHolonAsync(holon, actor);
                Assert.False(saved.IsError, saved.Message);
                return holon;
            }
            async Task Change(Holon holon, string name)
            {
                holon.Name = name;
                var saved = await holons.SaveHolonAsync(holon, actor);
                Assert.False(saved.IsError, saved.Message);
            }
            async Task<string> Name(NextGenSoftware.OASIS.API.Core.Interfaces.IOASISStorageProvider store, Guid id)
                => (await store.LoadHolonAsync(id, loadChildren: false)).Result?.Name;
            async Task Returned()
            {
                var client = new MongoClient(uri);
                for (var attempt = 0; ; attempt++)
                {
                    try { await client.GetDatabase(database).ListCollectionNamesAsync(); return; }
                    catch when (attempt < 30) { await Task.Delay(2000); }
                }
            }

            Holon before = null, toDelete = null, edited = null, during = null;
            await Step("the file is registered while MongoDB is empty", Deliver);
            await Step("saves reach LocalFile while MongoDB is up", async () =>
            {
                before = await Save("before the outage");
                toDelete = await Save("deleted in the outage");
                edited = await Save("edited in the outage, before");
                await Deliver();
                foreach (var record in new[] { before, toDelete, edited })
                    Assert.Equal(record.Name, await Name(files, record.Id));
            });
            await Step("LocalFile can queue for MongoDB and is marked caught up", async () =>
            {
                var storage = (await ((NextGenSoftware.OASIS.API.Core.Interfaces.ICosmicStorageIdentityProvider)files)
                    .CaptureStorageIdentityAsync()).Result;
                var mark = (await files.Replica.ReadCaughtUpMarkAsync(mongo.ProviderType.Value)).Result;
                Assert.NotNull(mark);
                Assert.Equal(storage.BindingFingerprint, mark.TargetBinding);
                Assert.True(mark.Unfinished.IsComplete);
            });

            Docker("stop");
            await Step("read succeeds while MongoDB is down",
                async () => Assert.Equal(before.Name, (await holons.LoadHolonAsync(before.Id, loadChildren: false)).Result?.Name));
            await Step("edit succeeds while MongoDB is down", () => Change(edited, "edited on the copy"));
            await Step("save succeeds while MongoDB is down", async () => during = await Save("saved in the outage"));
            await Step("delete succeeds while MongoDB is down", async () =>
            {
                var deleted = await holons.DeleteHolonAsync(toDelete.Id, actor, softDelete: false);
                Assert.False(deleted.IsError, deleted.Message);
            });
            Docker("start");
            await Step("MongoDB returns", Returned);
            await Step("delivery runs after the outage", async () => { await Deliver(); await Deliver(); });
            await Step("both stores hold the same records", async () =>
            {
                Assert.Equal("edited on the copy", await Name(mongo, edited.Id));
                Assert.Equal(during.Name, await Name(mongo, during.Id));
                Assert.Null(await Name(mongo, toDelete.Id));
                foreach (var record in new[] { before, toDelete, edited, during })
                    Assert.Equal(await Name(mongo, record.Id), await Name(files, record.Id));
            });
            await Step("a later MongoDB edit reaches LocalFile", async () =>
            {
                await Change(edited, "edited on MongoDB afterwards");
                await Deliver();
                Assert.Equal(edited.Name, await Name(mongo, edited.Id));
                Assert.Equal(edited.Name, await Name(files, edited.Id));
            });

            var passed = steps.Count(step => step.Failure == null);
            foreach (var step in steps)
                Console.WriteLine($"LOCALFILE|{(step.Failure == null ? "PASS" : "FAIL")}|{step.Name}|{step.Failure}");
            Assert.True(passed == steps.Count, $"{passed}/{steps.Count} outage steps pass: "
                + string.Join("; ", steps.Where(step => step.Failure != null).Select(step => step.Name)));
        }
        finally
        {
            await files.DeActivateProviderAsync();
            folder.Delete(true);
            try { await new MongoClient(uri).DropDatabaseAsync(database); } catch (MongoException) { }
        }
    }
}
