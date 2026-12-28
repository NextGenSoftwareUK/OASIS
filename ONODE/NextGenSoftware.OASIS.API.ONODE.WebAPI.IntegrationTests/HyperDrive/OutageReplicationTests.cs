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
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.HyperDrive;

/// <summary>A clock the outage steps move forward, so days of retries need no waiting.</summary>
internal sealed class MovableClock : NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization.IHyperDriveClock
{
    public DateTime UtcNow { get; set; }
}

/// <summary>Stage 1 of the two-way replication design: MongoDB is stopped mid-run, saves and deletes carry on, and when
/// it returns both stores are compared. Every step is reported; the test fails until all of them pass.
/// Neo4j and the avatar sign-in steps join in later stages.</summary>
[Collection("replica-mongo")]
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
        var otherFile = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "other.db")};Pooling=False");
        var lateFile = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "late.db")};Pooling=False");
        var steps = new List<(string Name, string Failure)>();
        // The same store and database, giving up on a stopped server quickly, for hundreds of attempts.
        var quickly = new MongoUrlBuilder(uri)
            { ServerSelectionTimeout = TimeSpan.FromMilliseconds(100) }.ToString();
        var quickMongo = new MongoDBOASIS(quickly, database);

        void Docker(string command)
        {
            using var process = Process.Start("docker", command + " " + container);
            process.WaitForExit();
            if (process.ExitCode != 0) throw new InvalidOperationException("docker " + command + " failed.");
        }

        try
        {
            Assert.False((await mongo.ActivateProviderAsync()).IsError);
            Assert.False((await quickMongo.ActivateProviderAsync()).IsError);
            Assert.False((await sqlite.ActivateProviderAsync()).IsError);
            Assert.False((await otherFile.ActivateProviderAsync()).IsError);
            Assert.False((await lateFile.ActivateProviderAsync()).IsError);
            var serving = new NextGenSoftware.OASIS.API.Core.Configuration.OASISHyperDriveConfig
                { ServeFromReplicaInOutage = true, AcceptWritesOnReplicaInOutage = true,
                  ReplicaCaughtUpWindowSeconds = 3600 };
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(),
                  OASISHyperDriveConfig = serving } };
            // One manager per host: each has MongoDB and its own SQLite file.
            ProviderManager Host(SQLLiteDBOASIS file)
            {
                var host = new ProviderManager(null, dna);
                host.RegisterProvider(mongo);
                host.RegisterProvider(file);
                var both = new[] { mongo.ProviderType, file.ProviderType };
                host.IsAutoFailOverEnabled = true;
                host.IsAutoReplicationEnabled = true;
                host.IsAutoLoadBalanceEnabled = false;
                Assert.False(host.SetAndReplaceAutoFailOverListForProviders(both.ToList()).IsError);
                Assert.False(host.SetAndReplaceAutoReplicationListForProviders(both.ToList()).IsError);
                return host;
            }
            var providers = Host(sqlite);
            var otherProviders = Host(otherFile);
            var lateProviders = Host(lateFile);
            var holons = new HolonManager(mongo, dna, providers);
            var lateHolons = new HolonManager(mongo, dna, lateProviders);
            var actor = Guid.NewGuid();
            NextGenSoftware.OASIS.API.Core.OASISRequestContext.CurrentAvatarId = actor;
            // These steps stand for data reads shown to their owner.
            using var shown = NextGenSoftware.OASIS.API.Core.OASISRequestContext.AllowCopyAnswer();
            Holon fromCopy = null;
            // What a caller or an avatar's saved settings might send to narrow replication.
            var narrowed = new NextGenSoftware.OASIS.API.Core.Configuration.ProviderRoutingOverrides(
                autoReplicationEnabled: false, replicationProviders: new[] { mongo.ProviderType.Value });
            async Task Narrowed(bool byAvatar, Func<Task> check)
            {
                if (byAvatar) NextGenSoftware.OASIS.API.Core.OASISRequestContext.AvatarRoutingOverrides = narrowed;
                else NextGenSoftware.OASIS.API.Core.OASISRequestContext.RequestRoutingOverrides = narrowed;
                try { await check(); }
                finally
                {
                    NextGenSoftware.OASIS.API.Core.OASISRequestContext.AvatarRoutingOverrides = null;
                    NextGenSoftware.OASIS.API.Core.OASISRequestContext.RequestRoutingOverrides = null;
                }
            }

            async Task DeliverOn(ProviderManager host)
            {
                using var worker = new HolonReplicationDeliveryHostedService(
                    new ConsoleWarningLogger<HolonReplicationDeliveryHostedService>(), () => host, () => true, () => 1);
                await worker.DeliverAsync(CancellationToken.None);
            }
            async Task Deliver()
            {
                await DeliverOn(providers);
                await DeliverOn(otherProviders);
            }
            async Task<NextGenSoftware.OASIS.API.Core.Interfaces.IHolonReplicationDestinationLifecycle> Files()
                => (NextGenSoftware.OASIS.API.Core.Interfaces.IHolonReplicationDestinationLifecycle)
                    mongo.GetBoundHolonReplicationOutbox((await mongo.CaptureStorageIdentityAsync()).Result).Result;
            async Task<int> RegisteredFiles()
                => (await (await Files()).ReadDestinationBindingsAsync(sqlite.ProviderType.Value)).Result.Count;
            async Task Step(string name, Func<Task> check)
            {
                try
                {
                    var running = check();
                    if (await Task.WhenAny(running, Task.Delay(TimeSpan.FromSeconds(90))) != running)
                    {
                        // A check left running would change shared settings in the middle of a later step.
                        await Task.WhenAny(running, Task.Delay(TimeSpan.FromMinutes(5)));
                        throw new TimeoutException("No answer in 90 seconds.");
                    }
                    await running;
                    steps.Add((name, null));
                }
                catch (Exception error) { steps.Add((name, error.Message.ReplaceLineEndings(" "))); }
            }
            async Task<Holon> Save(string name)
            {
                // The id is left to the save: a caller-chosen id is unknown to a replica and is refused there.
                var holon = new Holon { Name = name };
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

            Holon before = null, toDelete = null, during = null, edited = null, contested = null, shared = null;
            await Step("workers register their SQLite files while MongoDB is empty", async () =>
            {
                await Deliver();
                Assert.Equal(2, await RegisteredFiles());
            });
            await Step("save reaches SQLite while MongoDB is up", async () =>
            {
                before = await Save("before the outage"); toDelete = await Save("deleted in the outage");
                edited = await Save("edited in the outage, before");
                contested = await Save("changed on both sides, before");
                shared = new Holon { Name = "public before the outage", IsPublic = true };
                Assert.False((await holons.SaveHolonAsync(shared, actor)).IsError);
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

            await Step("a save registers no SQLite file", async () =>
            {
                var saved = await lateHolons.SaveHolonAsync(new Holon { Name = "saved by a host with no worker yet" }, actor);
                Assert.False(saved.IsError, saved.Message);
                Assert.Equal(2, await RegisteredFiles());
            });
            await Step("a file registered after records exist is not marked complete", async () =>
            {
                await DeliverOn(lateProviders);
                var mark = (await lateFile.ReadCaughtUpMarkAsync(mongo.ProviderType.Value)).Result;
                Assert.NotNull(mark);
                Assert.False(mark.Unfinished.IsComplete);
            });

            await Step("the running worker copies a save within seconds", async () =>
            {
                using var worker = new HolonReplicationDeliveryHostedService(
                    new ConsoleWarningLogger<HolonReplicationDeliveryHostedService>(), () => providers, () => true, () => 1);
                await worker.StartAsync(CancellationToken.None);
                try
                {
                    // Let the first pass finish, so the delay measured is the wake-up and not the start.
                    await Task.Delay(TimeSpan.FromSeconds(3));
                    var delays = new List<double>();
                    for (var attempt = 0; attempt < 10; attempt++)
                    {
                        var record = new Holon { Name = "copied in the background " + attempt };
                        Assert.False((await holons.SaveHolonAsync(record, actor)).IsError);
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        while (await Name(sqlite, record.Id) != record.Name)
                        {
                            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "Not copied after 20 s.");
                            await Task.Delay(50);
                        }
                        delays.Add(clock.Elapsed.TotalMilliseconds);
                    }
                    delays.Sort();
                    Console.WriteLine($"OUTAGE|DELAY|median {delays[delays.Count / 2]:0} ms|max {delays[^1]:0} ms");
                    Assert.True(delays[delays.Count / 2] < 5000, $"Median copy delay {delays[delays.Count / 2]:0} ms.");
                }
                finally { await worker.StopAsync(CancellationToken.None); }
            });
            await Step("a stopped copy neither slows nor fails a save", async () =>
            {
                var record = new Holon { Name = "saved while the copy is locked" };
                using (var locked = new Microsoft.Data.Sqlite.SqliteConnection(
                    $"Data Source={Path.Combine(folder.FullName, "second.db")};Pooling=False"))
                {
                    locked.Open();
                    using var begin = locked.CreateCommand();
                    begin.CommandText = "BEGIN EXCLUSIVE";
                    begin.ExecuteNonQuery();
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    var saved = await holons.SaveHolonAsync(record, actor);
                    Assert.False(saved.IsError, saved.Message);
                    Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"The save took {clock.Elapsed.TotalSeconds:0.0} s.");
                    Console.WriteLine($"OUTAGE|SAVE-WITH-STOPPED-COPY|{clock.ElapsedMilliseconds} ms");
                    Assert.Equal(record.Name, await Name(mongo, record.Id));
                }
                await Deliver();
                Assert.Equal(record.Name, await Name(sqlite, record.Id));
            });
            await Step("load balancing never reads a copy that is behind", async () =>
            {
                var record = new Holon { Name = "first" };
                Assert.False((await holons.SaveHolonAsync(record, actor)).IsError);
                await Deliver();
                record.Name = "second, not yet on the copy";
                Assert.False((await holons.SaveHolonAsync(record, actor)).IsError);
                Assert.Equal("first", await Name(sqlite, record.Id));
                Assert.False(providers.SetAndReplaceAutoLoadBalanceListForProviders(new[] { sqlite.ProviderType }.ToList()).IsError);
                providers.IsAutoLoadBalanceEnabled = true;
                try
                {
                    // Bound to no store, as the data API's manager is, so the balancer chooses.
                    var unbound = new HolonManager(null, dna, providers);
                    for (var attempt = 0; attempt < 5; attempt++)
                        Assert.Equal(record.Name, (await unbound.LoadHolonAsync(record.Id, loadChildren: false)).Result?.Name);
                }
                finally { providers.IsAutoLoadBalanceEnabled = false; }
                await Deliver();
            });

            Docker("stop");
            await Step("with writes switched off, a change is refused and a read says it is from a copy", async () =>
            {
                serving.AcceptWritesOnReplicaInOutage = false;
                try
                {
                    var saved = await holons.SaveHolonAsync(new Holon { Name = "refused" }, actor);
                    Assert.True(saved.IsError);
                    Assert.Contains("Try again", saved.Message);
                    Assert.True((await holons.DeleteHolonAsync(toDelete.Id, actor, softDelete: true)).IsError);
                    var loaded = await holons.LoadHolonAsync(before.Id, loadChildren: false);
                    Assert.False(loaded.IsError, loaded.Message);
                    Assert.Equal(before.Name, loaded.Result?.Name);
                    Assert.Contains(loaded.InnerMessages, message => message.StartsWith("Served from the copy", StringComparison.Ordinal));
                    Assert.NotNull(loaded.CopyAsOfUtc);
                    fromCopy = (Holon)loaded.Result;
                }
                finally { serving.AcceptWritesOnReplicaInOutage = true; }
            });
            await Step("a copy confirmed too long before the outage gives an error, not old data", async () =>
            {
                // As if its last confirmation were an hour older than allowed.
                serving.ReplicaCaughtUpWindowSeconds = -3600;
                try
                {
                    var loaded = await holons.LoadHolonAsync(before.Id, loadChildren: false);
                    Assert.True(loaded.IsError);
                    Assert.Null(loaded.Result);
                    Assert.Contains("Try again", loaded.Message);
                }
                finally { serving.ReplicaCaughtUpWindowSeconds = 3600; }
            });
            await Step("a read that decides access or value is never answered by a copy", async () =>
            {
                using var deciding = NextGenSoftware.OASIS.API.Core.OASISRequestContext.AllowCopyAnswer(false);
                Assert.True((await holons.LoadHolonAsync(before.Id, loadChildren: false)).IsError);
            });
            await Step("with serving switched off, reads, saves and deletes are refused", async () =>
            {
                serving.ServeFromReplicaInOutage = false;
                try
                {
                    Assert.True((await holons.LoadHolonAsync(toDelete.Id, loadChildren: false)).IsError);
                    Assert.True((await holons.SaveHolonAsync(new Holon { Name = "refused" }, actor)).IsError);
                    Assert.True((await holons.DeleteHolonAsync(toDelete.Id, actor, softDelete: true)).IsError);
                    Assert.True((await holons.DeleteHolonAsync(toDelete.Id, actor, softDelete: false)).IsError);
                }
                finally { serving.ServeFromReplicaInOutage = true; }
            });
            // One step for each, as every refused call waits for MongoDB to be given up on.
            foreach (var byAvatar in new[] { false, true })
                await Step($"narrowing replication by {(byAvatar ? "avatar setting" : "request")} does not open the copy", async () =>
                {
                    serving.ServeFromReplicaInOutage = false;
                    try
                    {
                        await Narrowed(byAvatar, async () =>
                        {
                            Assert.True((await holons.LoadHolonAsync(toDelete.Id, loadChildren: false)).IsError);
                            Assert.True((await holons.LoadAllHolonsAsync()).IsError);
                            Assert.True((await holons.SaveHolonAsync(new Holon { Name = "refused" }, actor)).IsError);
                            Assert.True((await holons.DeleteHolonAsync(toDelete.Id, actor, softDelete: false)).IsError);
                        });
                    }
                    finally { serving.ServeFromReplicaInOutage = true; }
                });
            // A host that starts now cannot activate MongoDB, so its SQLite file is the store in use.
            var restarted = Host(new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "second.db")};Pooling=False"));
            NextGenSoftware.OASIS.API.Core.Interfaces.IOASISStorageProvider restartedFile = null;
            HolonManager restartedHolons = null;
            await Step("a host restarted in the outage still treats MongoDB as the main store", async () =>
            {
                restartedFile = restarted.GetStorageProvider(sqlite.ProviderType.Value);
                Assert.False((await restartedFile.ActivateProviderAsync()).IsError);
                Assert.False((await restarted.SetAndActivateCurrentStorageProviderAsync(sqlite.ProviderType.Value, false)).IsError);
                restartedHolons = new HolonManager(restartedFile, dna, restarted);
                Assert.Equal(mongo.ProviderType.Value, restarted.NodeStorageProviderType);
            });
            await Step("the restarted host refuses everything with serving switched off", async () =>
            {
                serving.ServeFromReplicaInOutage = false;
                try
                {
                    Assert.True((await restartedHolons.LoadHolonAsync(toDelete.Id, loadChildren: false)).IsError);
                    Assert.True((await restartedHolons.LoadAllHolonsAsync()).IsError);
                    Assert.True((await restartedHolons.SaveHolonAsync(new Holon { Name = "refused" }, actor)).IsError);
                    Assert.True((await restartedHolons.DeleteHolonAsync(toDelete.Id, actor, softDelete: true)).IsError);
                    Assert.True((await restartedHolons.DeleteHolonAsync(toDelete.Id, actor, softDelete: false)).IsError);
                }
                finally { serving.ServeFromReplicaInOutage = true; }
            });
            await Step("the restarted host serves only the creator with serving switched on", async () =>
            {
                Assert.Equal(before.Name, (await restartedHolons.LoadHolonAsync(before.Id, loadChildren: false)).Result?.Name);
                NextGenSoftware.OASIS.API.Core.OASISRequestContext.CurrentAvatarId = Guid.NewGuid();
                try { Assert.True((await restartedHolons.LoadHolonAsync(before.Id, loadChildren: false)).IsError); }
                finally { NextGenSoftware.OASIS.API.Core.OASISRequestContext.CurrentAvatarId = actor; }
            });
            await Step("an owned write sent straight to the copy is refused", async () =>
            {
                var direct = (await sqlite.LoadHolonAsync(before.Id, loadChildren: false)).Result;
                direct.Name = "written straight to the copy";
                var saved = await holons.SaveHolonAsync(direct, actor,
                    new NextGenSoftware.OASIS.API.Core.Interfaces.CosmicWriteOptions(Guid.NewGuid(),
                        new Dictionary<Guid, Guid?> { [direct.Id] = Guid.NewGuid() }),
                    providerType: sqlite.ProviderType.Value);
                Assert.Equal("HYPERDRIVE_REPLICA_REFUSED", saved.ErrorCode);
            });
            await Step("another avatar is not served by the copy", async () =>
            {
                NextGenSoftware.OASIS.API.Core.OASISRequestContext.CurrentAvatarId = Guid.NewGuid();
                try { Assert.True((await holons.LoadHolonAsync(before.Id, loadChildren: false)).IsError); }
                finally { NextGenSoftware.OASIS.API.Core.OASISRequestContext.CurrentAvatarId = actor; }
            });
            await Step("a copy that is not complete refuses reads, saves and soft deletes", async () =>
            {
                Assert.True((await lateHolons.LoadHolonAsync(before.Id, loadChildren: false)).IsError);
                Assert.True((await lateHolons.SaveHolonAsync(new Holon { Name = "refused" }, actor)).IsError);
                Assert.True((await lateHolons.DeleteHolonAsync(before.Id, actor, softDelete: true)).IsError);
            });
            await Step("edit succeeds while MongoDB is down", async () =>
            {
                edited.Name = "edited on the copy";
                var saved = await holons.SaveHolonAsync(edited, actor);
                Assert.False(saved.IsError, saved.Message);
            });
            await Step("save succeeds while MongoDB is down", async () => during = await Save("saved in the outage"));
            await Step("delete succeeds while MongoDB is down", () => Delete(toDelete.Id));
            await Step("a record is unshared while MongoDB is down", async () =>
            {
                shared.IsPublic = false;
                Assert.False((await holons.SaveHolonAsync(shared, actor)).IsError);
            });
            await Step("a record to be changed on both sides is changed on the copy", async () =>
            {
                contested.Name = "changed on the copy";
                Assert.False((await holons.SaveHolonAsync(contested, actor)).IsError);
            });
            await Step("the copy answers its avatar's look-up of a write, only with serving switched on", async () =>
            {
                var answered = await holons.ReadHolonWritePreparationAsync(Guid.NewGuid(), actor, sqlite.ProviderType.Value);
                Assert.False(answered.IsError, answered.Message);
                serving.ServeFromReplicaInOutage = false;
                try
                {
                    var refused = await holons.ReadHolonWritePreparationAsync(Guid.NewGuid(), actor, sqlite.ProviderType.Value);
                    Assert.Equal("HYPERDRIVE_REPLICA_REFUSED", refused.ErrorCode);
                }
                finally { serving.ServeFromReplicaInOutage = true; }
            });
            await Step("read succeeds while MongoDB is down", async () =>
            {
                var loaded = await holons.LoadHolonAsync(before.Id, loadChildren: false);
                Assert.Equal(before.Name, loaded.Result?.Name);
            });
            var secondFile = $"Data Source={Path.Combine(folder.FullName, "second.db")};Pooling=False";
            async Task<long> Scalar(string command)
            {
                await using var connection = new Microsoft.Data.Sqlite.SqliteConnection(secondFile);
                await connection.OpenAsync();
                await using var sql = connection.CreateCommand();
                sql.CommandText = command;
                return Convert.ToInt64(await sql.ExecuteScalarAsync());
            }
            // The hosted worker attempts the stopped store; its failure must be recognised as unreachable.
            // Outside Step: every call to the stopped store waits for it to be given up on.
            try
            {
                await DeliverOn(providers).WaitAsync(TimeSpan.FromMinutes(5));
                Assert.NotEqual(0, await Scalar("SELECT COUNT(*) FROM CosmicHolonOutbox WHERE AttemptCount>0 AND DeliveryState='Pending'"));
                Assert.Equal(0, await Scalar("SELECT COUNT(*) FROM CosmicHolonOutbox WHERE DeliveryState='ReconciliationRequired'"));
                Assert.Equal(0, await Scalar("SELECT COUNT(*) FROM CosmicHolonOutbox WHERE instr(LastErrorMessage,'[refused=')>0 AND instr(LastErrorMessage,'[refused=0]')=0"));
                steps.Add(("the worker's attempt on the stopped store counts no refusal", null));
            }
            catch (Exception error) { steps.Add(("the worker's attempt on the stopped store counts no refusal", error.Message.ReplaceLineEndings(" "))); }

            var clock = new MovableClock { UtcNow = DateTime.UtcNow };
            var began = clock.UtcNow;
            foreach (var down in new[] { TimeSpan.FromHours(1), TimeSpan.FromDays(3) })
            {
                var name = $"a delivery is still queued after {down.TotalHours} hours with the main store down";
                try
                {
                    var queue = new SqliteHolonReplicationOutbox(secondFile, clock);
                    var head = (await queue.ReadRouteHeadsAsync(64, null)).Result.Heads
                        .First(value => value.NativeRoute != null && value.State == NextGenSoftware.OASIS.API.Core.Interfaces.HolonDeliveryState.Pending);
                    var route = head.NativeRoute;
                    var dispatcher = new NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.HolonOutboxDispatcher(queue,
                        new[] { new NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.CommittedHolonReplicaTarget(head.TargetId,
                            quickMongo, route.TargetStorage.Authority, route.SourceId, sqlite.ProviderType.Value,
                            new CommittedOwnerReplicationPolicy(), "outage-clock", Guid.NewGuid(), route.PolicyBinding, route.TargetStorage) },
                        "outage-clock", clock);
                    while (clock.UtcNow - began < down)
                    {
                        var due = await Scalar($"SELECT NextAttemptUtcTicks FROM CosmicHolonOutbox WHERE Sequence={head.Sequence}");
                        if (due > clock.UtcNow.Ticks) clock.UtcNow = new DateTime(due, DateTimeKind.Utc);
                        var attempted = await dispatcher.DispatchOnceAsync(head.TargetId, 1);
                        Assert.False(attempted.IsError, attempted.Message);
                        Assert.Equal(1, attempted.Result.DeferredCount);
                    }
                    Assert.True(await Scalar($"SELECT AttemptCount FROM CosmicHolonOutbox WHERE Sequence={head.Sequence}") > 10);
                    Assert.Equal(0, await Scalar("SELECT COUNT(*) FROM CosmicHolonOutbox WHERE DeliveryState='ReconciliationRequired'"));
                    steps.Add((name, null));
                }
                catch (Exception error) { steps.Add((name, error.Message.ReplaceLineEndings(" "))); }
            }
            // The simulated days put retry times ahead of the real clock; make them due, keeping the attempt counts.
            await Scalar("UPDATE CosmicHolonOutbox SET NextAttemptUtcTicks=0 WHERE DeliveryState='Pending'; SELECT 0");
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
            await Step("the same record is changed on MongoDB before delivery", async () =>
            {
                var current = (await mongo.LoadHolonAsync(contested.Id, loadChildren: false)).Result;
                current.Name = "changed on MongoDB";
                var saved = await holons.SaveHolonAsync(current, actor);
                Assert.False(saved.IsError, saved.Message);
            });
            await Step("the restarted host works on MongoDB again, with serving switched off", async () =>
            {
                serving.ServeFromReplicaInOutage = false;
                try
                {
                    Assert.Equal(mongo.ProviderType.Value, restarted.NodeStorageProviderType);
                    var record = new Holon { Name = "saved on the restarted host" };
                    var created = await restartedHolons.SaveHolonAsync(record, actor);
                    Assert.False(created.IsError, created.Message);
                    Assert.Equal(record.Name, await Name(mongo, record.Id));
                    var loaded = await restartedHolons.LoadHolonAsync(record.Id, loadChildren: false);
                    Assert.False(loaded.IsError, loaded.Message);
                    Assert.Equal(record.Name, loaded.Result?.Name);
                    var listed = await restartedHolons.LoadAllHolonsAsync();
                    Assert.False(listed.IsError, listed.Message);
                    var other = Guid.NewGuid();
                    NextGenSoftware.OASIS.API.Core.OASISRequestContext.CurrentAvatarId = other;
                    try
                    {
                        record.Name = "saved by another avatar";
                        var saved = await restartedHolons.SaveHolonAsync(record, other);
                        Assert.False(saved.IsError, saved.Message);
                        Assert.Equal(record.Name, await Name(mongo, record.Id));
                    }
                    finally { NextGenSoftware.OASIS.API.Core.OASISRequestContext.CurrentAvatarId = actor; }
                    var deleted = await restartedHolons.DeleteHolonAsync(record.Id, actor, softDelete: false);
                    Assert.False(deleted.IsError, deleted.Message);
                    Assert.Null(await Name(mongo, record.Id));
                }
                finally
                {
                    serving.ServeFromReplicaInOutage = true;
                    await restartedFile.DeActivateProviderAsync();
                }
            });
            await Step("delivery runs after the outage", async () => { await Deliver(); await Deliver(); });
            await Step("a save made from a copy's answer cannot overwrite a newer record", async () =>
            {
                var current = (await mongo.LoadHolonAsync(before.Id, loadChildren: false)).Result;
                current.Name = "newer on MongoDB";
                Assert.False((await holons.SaveHolonAsync(current, actor)).IsError);
                fromCopy.Name = "made from the copy";
                Assert.True((await holons.SaveHolonAsync(fromCopy, actor)).IsError);
                Assert.Equal("newer on MongoDB", await Name(mongo, before.Id));
                await Deliver();
            });
            await Step("outage save is copied to MongoDB", async () => Assert.Equal(during.Name, await Name(mongo, during.Id)));
            await Step("outage delete reaches MongoDB", async () => Assert.Null(await Name(mongo, toDelete.Id)));
            await Step("outage delete stays deleted on SQLite", async () => Assert.Null(await Name(sqlite, toDelete.Id)));
            await Step("outage edit of a record first saved on MongoDB reaches MongoDB",
                async () => Assert.Equal("edited on the copy", await Name(mongo, edited.Id)));
            await Step("delivery leaves both files complete", async () =>
            {
                Assert.True((await sqlite.ReadCaughtUpMarkAsync(mongo.ProviderType.Value)).Result.Unfinished.IsComplete);
                Assert.True((await otherFile.ReadCaughtUpMarkAsync(mongo.ProviderType.Value)).Result.Unfinished.IsComplete);
            });
            await Step("changes from one file reach the second file through MongoDB", async () =>
            {
                Assert.Equal("edited on the copy", await Name(otherFile, edited.Id));
                Assert.Equal(during.Name, await Name(otherFile, during.Id));
                Assert.Null(await Name(otherFile, toDelete.Id));
            });
            await Step("the unshare reaches MongoDB and the second file", async () =>
            {
                Assert.False((await mongo.LoadHolonAsync(shared.Id, loadChildren: false)).Result.IsPublic);
                Assert.False((await otherFile.LoadHolonAsync(shared.Id, loadChildren: false)).Result.IsPublic);
            });
            await Step("a record changed on both sides is held, not overwritten", async () =>
            {
                Assert.Equal("changed on MongoDB", await Name(mongo, contested.Id));
                Assert.Equal("changed on the copy", await Name(sqlite, contested.Id));
            });
            await Step("a later MongoDB edit of that record reaches SQLite", async () =>
            {
                edited.Name = "edited on MongoDB afterwards";
                var saved = await holons.SaveHolonAsync(edited, actor);
                Assert.False(saved.IsError, saved.Message);
                await Deliver();
                Assert.Equal(edited.Name, await Name(mongo, edited.Id));
                Assert.Equal(edited.Name, await Name(sqlite, edited.Id));
                await DeliverOn(otherProviders);
                Assert.Equal(edited.Name, await Name(otherFile, edited.Id));
            });
            await Step("a save with replication narrowed still reaches both files", async () =>
                await Narrowed(false, async () =>
                {
                    var saved = await Save("saved with narrowed settings");
                    await Deliver();
                    Assert.Equal(saved.Name, await Name(sqlite, saved.Id));
                    Assert.Equal(saved.Name, await Name(otherFile, saved.Id));
                }));
            await Step("both stores hold the same records", async () =>
            {
                foreach (var record in new[] { before, toDelete, during, edited, shared })
                    Assert.Equal(await Name(mongo, record.Id), await Name(sqlite, record.Id));
            });
            var otherHolons = new HolonManager(mongo, dna, otherProviders);
            await Deliver();
            Docker("stop");
            await Step("a second outage is served from both files", async () =>
            {
                Assert.Equal(during.Name, (await holons.LoadHolonAsync(during.Id, loadChildren: false)).Result?.Name);
                Assert.Equal(during.Name, (await otherHolons.LoadHolonAsync(during.Id, loadChildren: false)).Result?.Name);
            });
            Docker("start");
            await Step("MongoDB returns again", async () =>
            {
                var client = new MongoClient(uri);
                for (var attempt = 0; ; attempt++)
                {
                    try { await client.GetDatabase(database).ListCollectionNamesAsync(); return; }
                    catch when (attempt < 30) { await Task.Delay(2000); }
                }
            });
            await Step("a MongoDB write that queues nothing leaves both files incomplete", async () =>
            {
                var saved = await mongo.SaveHolonAsync(new Holon { Name = "not queued", CreatedByAvatarId = actor });
                Assert.False(saved.IsError, saved.Message);
                // The write marks the files in MongoDB; each file learns of it on its host's next pass.
                await Deliver();
                Assert.False((await sqlite.ReadCaughtUpMarkAsync(mongo.ProviderType.Value)).Result.Unfinished.IsComplete);
                Assert.False((await otherFile.ReadCaughtUpMarkAsync(mongo.ProviderType.Value)).Result.Unfinished.IsComplete);
            });
            await Step("unseen files are retired and stay incomplete when they return", async () =>
            {
                var own = (await sqlite.CaptureStorageIdentityAsync()).Result;
                var files = (NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.IHolonReplicaHostLifecycle)await Files();
                var registered = await RegisteredFiles();
                Assert.False((await files.RenewDestinationAsync(own, TimeSpan.Zero)).IsError);
                Assert.Equal(registered, await RegisteredFiles());
                // Only files this host is shown to have replaced are retired.
                foreach (var file in new[] { otherFile, lateFile })
                    Assert.False((await files.RenewDestinationAsync((await file.CaptureStorageIdentityAsync()).Result,
                        TimeSpan.FromDays(30), "replaced-host", DateTime.UtcNow)).IsError);
                Assert.False((await files.RenewDestinationAsync(own, TimeSpan.Zero, "replaced-host",
                    DateTime.UtcNow.AddSeconds(1))).IsError);
                Assert.Equal(1, await RegisteredFiles());
                await DeliverOn(otherProviders);
                Assert.Equal(1, await RegisteredFiles());
                Assert.False((await otherFile.ReadCaughtUpMarkAsync(mongo.ProviderType.Value)).Result.Unfinished.IsComplete);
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
            await quickMongo.DeActivateProviderAsync();
            await sqlite.DeActivateProviderAsync();
            await otherFile.DeActivateProviderAsync();
            await lateFile.DeActivateProviderAsync();
            folder.Delete(true);
            try { await new MongoClient(uri).DropDatabaseAsync(database); } catch (MongoException) { }
        }
    }

    [Fact]
    [Trait("Category", "Outage")]
    public async Task AnExistingDatabaseIsRefilledIntoAnEmptyFileAndSurvivesAnOutage()
    {
        var uri = Environment.GetEnvironmentVariable("OASIS_OUTAGE_MONGO")
            ?? throw new InvalidOperationException("OASIS_OUTAGE_MONGO must name a disposable MongoDB replica set.");
        var container = Environment.GetEnvironmentVariable("OASIS_OUTAGE_MONGO_CONTAINER")
            ?? throw new InvalidOperationException("OASIS_OUTAGE_MONGO_CONTAINER must name the container this test stops.");
        var database = "refill_" + Guid.NewGuid().ToString("N");
        var folder = Directory.CreateTempSubdirectory("refill-");
        var mongo = new MongoDBOASIS(uri, database);
        var seedFile = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "seed.db")};Pooling=False");
        var copy = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "copy.db")};Pooling=False");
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
            Assert.False((await seedFile.ActivateProviderAsync()).IsError);
            Assert.False((await copy.ActivateProviderAsync()).IsError);
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(),
                  OASISHyperDriveConfig = new NextGenSoftware.OASIS.API.Core.Configuration.OASISHyperDriveConfig
                      { ServeFromReplicaInOutage = true, AcceptWritesOnReplicaInOutage = true,
                  ReplicaCaughtUpWindowSeconds = 3600 } } };
            ProviderManager Host(SQLLiteDBOASIS file)
            {
                var host = new ProviderManager(null, dna);
                host.RegisterProvider(mongo);
                host.RegisterProvider(file);
                var both = new[] { mongo.ProviderType, file.ProviderType };
                host.IsAutoFailOverEnabled = true;
                host.IsAutoReplicationEnabled = true;
                host.IsAutoLoadBalanceEnabled = false;
                Assert.False(host.SetAndReplaceAutoFailOverListForProviders(both.ToList()).IsError);
                Assert.False(host.SetAndReplaceAutoReplicationListForProviders(both.ToList()).IsError);
                return host;
            }
            var seedHost = Host(seedFile);
            var copyHost = Host(copy);
            var seedHolons = new HolonManager(mongo, dna, seedHost);
            var holons = new HolonManager(mongo, dna, copyHost);
            var actor = Guid.NewGuid();
            NextGenSoftware.OASIS.API.Core.OASISRequestContext.CurrentAvatarId = actor;
            using var shown = NextGenSoftware.OASIS.API.Core.OASISRequestContext.AllowCopyAnswer();

            // Each call is a new worker, as after a restart. One record a second gives batches of ten.
            async Task Pass(ProviderManager host)
            {
                using var worker = new HolonReplicationDeliveryHostedService(
                    new ConsoleWarningLogger<HolonReplicationDeliveryHostedService>(), () => host, () => true, () => 1);
                worker.RefillSettings = () => new NextGenSoftware.OASIS.API.Core.Configuration.OASISHyperDriveConfig
                    { ReplicaRefillEnabled = true, ReplicaRefillRecordsPerSecond = 1, ReplicaRefillRetrySeconds = 1 };
                await worker.DeliverAsync(CancellationToken.None);
                await worker.RefillIdleAsync();
            }
            async Task<bool> IsComplete()
                => (await copy.ReadCaughtUpMarkAsync(mongo.ProviderType.Value)).Result?.Unfinished.IsComplete == true;
            async Task FillUntilComplete()
            {
                for (var pass = 0; pass < 20 && !await IsComplete(); pass++) await Pass(copyHost);
                Assert.True(await IsComplete(), "The copy did not become complete.");
            }
            async Task Step(string name, Func<Task> check)
            {
                try
                {
                    await check().WaitAsync(TimeSpan.FromMinutes(4));
                    steps.Add((name, null));
                }
                catch (Exception error) { steps.Add((name, error.Message.ReplaceLineEndings(" "))); }
            }
            async Task<Holon> Save(HolonManager manager, string name)
            {
                var holon = new Holon { Name = name };
                var saved = await manager.SaveHolonAsync(holon, actor);
                Assert.False(saved.IsError, saved.Message);
                return holon;
            }
            async Task<string> Name(NextGenSoftware.OASIS.API.Core.Interfaces.IOASISStorageProvider store, Guid id)
                => (await store.LoadHolonAsync(id, loadChildren: false)).Result?.Name;

            var records = new List<Holon>();
            Holon added = null, offline = null;
            await Step("MongoDB holds records before the file exists", async () =>
            {
                for (var index = 0; index < 14; index++) records.Add(await Save(seedHolons, "existing " + index));
                await Pass(seedHost);
            });
            await Step("after one batch the file is not complete", async () =>
            {
                await Pass(copyHost);
                Assert.False(await IsComplete());
            });
            await Step("records are saved, changed and deleted during the refill", async () =>
            {
                added = await Save(holons, "added during the refill");
                records[0].Name = "changed during the refill";
                Assert.False((await holons.SaveHolonAsync(records[0], actor)).IsError);
                records[13].Name = "also changed during the refill";
                Assert.False((await holons.SaveHolonAsync(records[13], actor)).IsError);
                Assert.False((await holons.DeleteHolonAsync(records[1].Id, actor, softDelete: false)).IsError);
            });
            await Step("the refill resumes in new workers and completes", FillUntilComplete);
            await Step("the waiting changes are delivered and the stores match", async () =>
            {
                await Pass(copyHost);
                await Pass(copyHost);
                foreach (var record in records.Append(added))
                    Assert.Equal(await Name(mongo, record.Id), await Name(copy, record.Id));
                var mark = (await copy.ReadCaughtUpMarkAsync(mongo.ProviderType.Value)).Result;
                Assert.Empty(mark.Unfinished.Records);
            });

            Docker("stop");
            await Step("the refilled copy serves and takes changes while MongoDB is down", async () =>
            {
                Assert.Equal(records[2].Name, (await holons.LoadHolonAsync(records[2].Id, loadChildren: false)).Result?.Name);
                records[2].Name = "changed in the outage";
                Assert.False((await holons.SaveHolonAsync(records[2], actor)).IsError);
                offline = await Save(holons, "saved in the outage");
            });
            Docker("start");
            await Step("MongoDB returns and the stores match", async () =>
            {
                var client = new MongoClient(uri);
                for (var attempt = 0; ; attempt++)
                {
                    try { await client.GetDatabase(database).ListCollectionNamesAsync(); break; }
                    catch when (attempt < 30) { await Task.Delay(2000); }
                }
                await Pass(copyHost);
                await Pass(copyHost);
                foreach (var record in records.Append(added).Append(offline))
                    Assert.Equal(await Name(mongo, record.Id), await Name(copy, record.Id));
            });
            await Step("a record only on the copy is listed, not served and not dropped", async () =>
            {
                // The main store loses one record with its history, and the file is filled again.
                var raw = new MongoClient(uri).GetDatabase(database);
                await mongo.Database.Holon.DeleteOneAsync(row => row.HolonId == records[3].Id);
                await raw.GetCollection<MongoDB.Bson.BsonDocument>("CosmicHolonLineageFence")
                    .DeleteOneAsync(new MongoDB.Bson.BsonDocument("_id", records[3].Id.ToString("D")));
                await raw.GetCollection<MongoDB.Bson.BsonDocument>("CosmicWriteReceipt")
                    .DeleteManyAsync(new MongoDB.Bson.BsonDocument("HolonIds", records[3].Id.ToString("D")));
                await raw.GetCollection<MongoDB.Bson.BsonDocument>("CosmicDestinationBinding")
                    .UpdateManyAsync(new MongoDB.Bson.BsonDocument(),
                        new MongoDB.Bson.BsonDocument("$set", new MongoDB.Bson.BsonDocument("Filled", false)));
                await Pass(copyHost);
                await FillUntilComplete();
                var mark = (await copy.ReadCaughtUpMarkAsync(mongo.ProviderType.Value)).Result;
                Assert.Contains(records[3].Id, mark.Unfinished.Records);
                Assert.Equal(records[3].Name, await Name(copy, records[3].Id));
                Assert.Null(await Name(mongo, records[3].Id));
            });
            await Step("the confirmed copy back returns it to MongoDB", async () =>
            {
                var listed = await NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.HolonReplicaRefill.CopyBackAsync(
                    copy, mongo, actor, false, 1000, 50, Guid.Empty, null);
                Assert.Contains(records[3].Id, listed.MissingIds);
                Assert.Null(await Name(mongo, records[3].Id));
                var applied = await NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.HolonReplicaRefill.CopyBackAsync(
                    copy, mongo, actor, true, 1000, 50, Guid.Empty, new[] { records[3].Id });
                Assert.Empty(applied.Failed);
                Assert.Equal(records[3].Name, await Name(mongo, records[3].Id));
            });
            await Step("requests read and save on the file while it is refilled", async () =>
            {
                var probe = new Holon { Name = "request 0" };
                Assert.False((await copy.SaveHolonAsync(probe)).IsError);
                await Pass(copyHost);
                await Pass(copyHost);
                // Records the copy may still lack, so the run writes to the file as well as reading it.
                var later = new List<Holon>();
                for (var index = 0; index < 5; index++) later.Add(await Save(seedHolons, "later " + index));
                var bindings = new MongoClient(uri).GetDatabase(database)
                    .GetCollection<MongoDB.Bson.BsonDocument>("CosmicDestinationBinding");
                var file = (await copy.CaptureStorageIdentityAsync()).Result.BindingFingerprint;
                var filter = new MongoDB.Bson.BsonDocument("_id", new MongoDB.Bson.BsonDocument("$regex", file));
                await bindings.UpdateManyAsync(filter, new MongoDB.Bson.BsonDocument("$set",
                    new MongoDB.Bson.BsonDocument { { "Filled", false }, { "RefillNotBeforeUtcTicks", 0L } }));
                await Pass(copyHost);

                using var finished = new CancellationTokenSource();
                var requests = Task.Run(async () =>
                {
                    var count = 0;
                    while (!finished.IsCancellationRequested)
                    {
                        var loaded = await copy.LoadHolonAsync(probe.Id, loadChildren: false);
                        Assert.False(loaded.IsError, loaded.Message);
                        loaded.Result.Name = "request " + ++count;
                        // Loaded without its children, so it is saved without selecting them.
                        var saved = await copy.SaveHolonAsync(loaded.Result, saveChildren: false);
                        Assert.False(saved.IsError, saved.Message);
                        await Task.Delay(5);
                    }
                    return count;
                });
                try { await FillUntilComplete(); }
                finally { finished.Cancel(); }
                Assert.True(await requests > 0);
                // A run already under way may be past a later record's id; its change waits and is delivered afterwards.
                await Pass(copyHost);
                await Pass(copyHost);
                // A failed run would have set the time it may be tried again.
                Assert.Equal(0L, (await bindings.Find(filter).SingleAsync())["RefillNotBeforeUtcTicks"].ToInt64());
                var wrong = new List<string>();
                foreach (var record in later)
                {
                    var held = await copy.LoadHolonAsync(record.Id, loadChildren: false);
                    if (held.Result?.Name == record.Name) continue;
                    var deliveries = await new MongoClient(uri).GetDatabase(database)
                        .GetCollection<MongoDB.Bson.BsonDocument>("CosmicHolonOutbox")
                        .Find(new MongoDB.Bson.BsonDocument("Records.Id", record.Id.ToString("D")))
                        .Project<MongoDB.Bson.BsonDocument>(new MongoDB.Bson.BsonDocument { { "TargetId", 1 }, { "Sequence", 1 },
                            { "DeliveryState", 1 }, { "AttemptCount", 1 }, { "LastErrorCode", 1 }, { "LastErrorMessage", 1 },
                            { "CoveredByRefill", 1 } })
                        .ToListAsync();
                    wrong.Add($"record {record.Id} expected '{record.Name}', on MongoDB '{await Name(mongo, record.Id)}', "
                        + $"on the copy '{held.Result?.Name ?? "<none>"}' ({held.ErrorCode} {held.Message}), "
                        + "deliveries " + string.Join(" ", deliveries.Select(row => row.ToString())));
                }
                Assert.True(wrong.Count == 0, $"Copy differs for file {file}: " + string.Join("; ", wrong)
                    + "; approval " + await bindings.Find(filter).Project<MongoDB.Bson.BsonDocument>(
                        new MongoDB.Bson.BsonDocument("RecordJson", 0)).SingleAsync());
            });

            var passed = steps.Count(step => step.Failure == null);
            foreach (var step in steps)
                Console.WriteLine($"REFILL|{(step.Failure == null ? "PASS" : "FAIL")}|{step.Name}|{step.Failure}");
            Assert.True(passed == steps.Count, $"{passed}/{steps.Count} refill steps pass: "
                + string.Join("; ", steps.Where(step => step.Failure != null).Select(step => step.Name)));
        }
        finally
        {
            await seedFile.DeActivateProviderAsync();
            await copy.DeActivateProviderAsync();
            folder.Delete(true);
            try { await new MongoClient(uri).DropDatabaseAsync(database); } catch (MongoException) { }
        }
    }

    [Fact]
    [Trait("Category", "Outage")]
    public async Task ARefillLeavesNoRecordStaleWithoutListingIt()
    {
        var uri = Environment.GetEnvironmentVariable("OASIS_OUTAGE_MONGO")
            ?? throw new InvalidOperationException("OASIS_OUTAGE_MONGO must name a disposable MongoDB replica set.");
        var container = Environment.GetEnvironmentVariable("OASIS_OUTAGE_MONGO_CONTAINER")
            ?? throw new InvalidOperationException("OASIS_OUTAGE_MONGO_CONTAINER must name the container this test stops.");
        var database = "verify_" + Guid.NewGuid().ToString("N");
        var folder = Directory.CreateTempSubdirectory("verify-");
        var mongo = new MongoDBOASIS(uri, database);
        var seedFile = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "seed.db")};Pooling=False");
        var copy = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "copy.db")};Pooling=False");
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
            Assert.False((await seedFile.ActivateProviderAsync()).IsError);
            Assert.False((await copy.ActivateProviderAsync()).IsError);
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(),
                  OASISHyperDriveConfig = new NextGenSoftware.OASIS.API.Core.Configuration.OASISHyperDriveConfig
                      { ServeFromReplicaInOutage = true, AcceptWritesOnReplicaInOutage = true,
                  ReplicaCaughtUpWindowSeconds = 3600 } } };
            ProviderManager Host(SQLLiteDBOASIS file)
            {
                var host = new ProviderManager(null, dna);
                host.RegisterProvider(mongo);
                host.RegisterProvider(file);
                var both = new[] { mongo.ProviderType, file.ProviderType };
                host.IsAutoFailOverEnabled = true;
                host.IsAutoReplicationEnabled = true;
                host.IsAutoLoadBalanceEnabled = false;
                Assert.False(host.SetAndReplaceAutoFailOverListForProviders(both.ToList()).IsError);
                Assert.False(host.SetAndReplaceAutoReplicationListForProviders(both.ToList()).IsError);
                return host;
            }
            var seedHost = Host(seedFile);
            var copyHost = Host(copy);
            var seedHolons = new HolonManager(mongo, dna, seedHost);
            var holons = new HolonManager(mongo, dna, copyHost);
            var actor = Guid.NewGuid();
            NextGenSoftware.OASIS.API.Core.OASISRequestContext.CurrentAvatarId = actor;
            using var shown = NextGenSoftware.OASIS.API.Core.OASISRequestContext.AllowCopyAnswer();
            var raw = new MongoClient(uri).GetDatabase(database);
            var bindings = raw.GetCollection<MongoDB.Bson.BsonDocument>("CosmicDestinationBinding");
            var outbox = raw.GetCollection<MongoDB.Bson.BsonDocument>("CosmicHolonOutbox");

            async Task Pass(ProviderManager host, bool refill = true, int maximumWaiting = 10000)
            {
                using var worker = new HolonReplicationDeliveryHostedService(
                    new ConsoleWarningLogger<HolonReplicationDeliveryHostedService>(), () => host, () => true, () => 1);
                worker.MaximumWaitingDeliveries = maximumWaiting;
                worker.RefillSettings = () => new NextGenSoftware.OASIS.API.Core.Configuration.OASISHyperDriveConfig
                    { ReplicaRefillEnabled = refill, ReplicaRefillRecordsPerSecond = 1, ReplicaRefillRetrySeconds = 1 };
                await worker.DeliverAsync(CancellationToken.None);
                await worker.RefillIdleAsync();
            }
            async Task<NextGenSoftware.OASIS.API.Core.Interfaces.HolonReplicationUnfinished> Unfinished()
                => (await copy.ReadCaughtUpMarkAsync(mongo.ProviderType.Value)).Result.Unfinished;
            // The first pass records that the file is no longer complete.
            async Task Refill()
            {
                await Pass(copyHost);
                for (var pass = 0; pass < 20 && !(await Unfinished()).IsComplete; pass++) await Pass(copyHost);
                Assert.True((await Unfinished()).IsComplete, "The copy did not become complete.");
                await Pass(copyHost);
                await Pass(copyHost);
            }
            Task EmptyTheFileMark() => bindings.UpdateManyAsync(new MongoDB.Bson.BsonDocument(),
                new MongoDB.Bson.BsonDocument("$set", new MongoDB.Bson.BsonDocument("Filled", false)));
            // The seeding host's file has its own deliveries, which only that host makes, so only the copy's are read.
            var copyTargetId = new NextGenSoftware.OASIS.API.Core.Configuration.HolonReplicationRouteBinding(
                (await mongo.CaptureStorageIdentityAsync()).Result, (await copy.CaptureStorageIdentityAsync()).Result,
                NextGenSoftware.OASIS.API.Core.Configuration.HolonReplicationRoutes.DefaultPolicyBinding).TargetId;
            MongoDB.Bson.BsonDocument RowsFor(Guid id) => new() { { "TargetId", copyTargetId }, { "Records.Id", id.ToString("D") },
                { "DeliveryState", new MongoDB.Bson.BsonDocument("$ne", "Completed") } };
            async Task Step(string name, Func<Task> check)
            {
                try
                {
                    await check().WaitAsync(TimeSpan.FromMinutes(4));
                    steps.Add((name, null));
                }
                catch (Exception error) { steps.Add((name, error.Message.ReplaceLineEndings(" "))); }
            }
            async Task<string> Name(NextGenSoftware.OASIS.API.Core.Interfaces.IOASISStorageProvider store, Guid id)
                => (await store.LoadHolonAsync(id, loadChildren: false)).Result?.Name;
            async Task Enrolled(Holon record, string name)
            {
                record.Name = name;
                var saved = await holons.SaveHolonAsync(record, actor);
                Assert.False(saved.IsError, saved.Message);
            }
            // A new revision written to the main store that queues nothing.
            async Task Plain(Guid id, string name)
            {
                var current = (await mongo.LoadHolonAsync(id, loadChildren: false)).Result;
                current.Name = name;
                current.PreviousVersionId = current.VersionId;
                current.VersionId = Guid.NewGuid();
                current.Version++;
                var saved = await mongo.SaveHolonAsync(current, saveChildren: false);
                Assert.False(saved.IsError, saved.Message);
            }

            var records = new List<Holon>();
            await Step("the file is filled from an existing database", async () =>
            {
                for (var index = 0; index < 5; index++)
                {
                    var record = new Holon { Name = "record " + index };
                    var saved = await seedHolons.SaveHolonAsync(record, actor);
                    Assert.False(saved.IsError, saved.Message);
                    records.Add(record);
                }
                await Pass(seedHost);
                await Refill();
                var listing = (NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.IHolonReplicaRecordListing)copy;
                var pages = await Task.WhenAll(Enumerable.Range(0, 20)
                    .Select(_ => listing.ReadHolonIdsAfterAsync(Guid.Empty, 100)));
                Assert.All(pages, page => Assert.Equal(pages[0], page));
                Assert.Superset(records.Select(record => record.Id).ToHashSet(), pages[0].ToHashSet());
            });
            await Step("an unqueued change to a copied record is brought up to date", async () =>
            {
                await Plain(records[0].Id, "changed without queueing");
                await Refill();
                Assert.Equal("changed without queueing", await Name(copy, records[0].Id));
                Assert.Empty((await Unfinished()).Records);
                Assert.Equal(0, await outbox.CountDocumentsAsync(RowsFor(records[0].Id)));
            });
            await Step("a change queued while its record is brought up to date is closed, not held", async () =>
            {
                await Plain(records[0].Id, "second unqueued change");
                var route = new NextGenSoftware.OASIS.API.Core.Configuration.HolonReplicationRouteBinding(
                    (await mongo.CaptureStorageIdentityAsync()).Result, (await copy.CaptureStorageIdentityAsync()).Result,
                    NextGenSoftware.OASIS.API.Core.Configuration.HolonReplicationRoutes.DefaultPolicyBinding);
                // The second read follows the loading of the page; the save lands between it and the refresh.
                var source = new HookedRefillSource(
                    (NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.IHolonReplicaRefillSource)mongo, 2, async () =>
                    {
                        var current = (await mongo.LoadHolonAsync(records[0].Id, loadChildren: false)).Result;
                        current.Name = "queued during the refresh";
                        var saved = await holons.SaveHolonAsync((Holon)current, actor);
                        Assert.False(saved.IsError, saved.Message);
                    });
                await NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.HolonReplicaRefill.RunBatchAsync(source, mongo,
                    copy, route, 50, TimeSpan.FromSeconds(1), Console.WriteLine);
                Assert.True(source.Ran, "The save did not run during the batch.");
                Assert.Equal("queued during the refresh", await Name(copy, records[0].Id));
                Assert.Equal(0, await outbox.CountDocumentsAsync(RowsFor(records[0].Id)));
                await Refill();
                var following = (await mongo.LoadHolonAsync(records[0].Id, loadChildren: false)).Result;
                await Enrolled((Holon)following, "the following change");
                await Pass(copyHost);
                Assert.Equal("the following change", await Name(copy, records[0].Id));
                Assert.Equal(0, await outbox.CountDocumentsAsync(RowsFor(records[0].Id)));
            });
            var stopped = new Holon();
            await Step("a run stopped after the copy leaves a delivery that then completes", async () =>
            {
                await Enrolled(stopped, "copied before the stop");
                await EmptyTheFileMark();
                var route = new NextGenSoftware.OASIS.API.Core.Configuration.HolonReplicationRouteBinding(
                    (await mongo.CaptureStorageIdentityAsync()).Result, (await copy.CaptureStorageIdentityAsync()).Result,
                    NextGenSoftware.OASIS.API.Core.Configuration.HolonReplicationRoutes.DefaultPolicyBinding);
                var source = new HookedRefillSource(
                    (NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.IHolonReplicaRefillSource)mongo, 0, null,
                    () => throw new InvalidOperationException("stopped before progress was saved"));
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.HolonReplicaRefill.RunBatchAsync(source, mongo,
                        copy, route, 50, TimeSpan.FromSeconds(1), Console.WriteLine));
                Assert.Equal("copied before the stop", await Name(copy, stopped.Id));
                Assert.NotEqual(0, await outbox.CountDocumentsAsync(RowsFor(stopped.Id)));
                await Pass(copyHost, refill: false);
                Assert.Equal(0, await outbox.CountDocumentsAsync(RowsFor(stopped.Id)));
                await Refill();
            });
            await Step("another VersionId at the version already held is refused", async () =>
            {
                var current = (await mongo.LoadHolonAsync(stopped.Id, loadChildren: false)).Result;
                var identity = (await copy.CaptureStorageIdentityAsync()).Result;
                var route = new NextGenSoftware.OASIS.API.Core.Configuration.HolonReplicationRouteBinding(
                    (await mongo.CaptureStorageIdentityAsync()).Result, identity,
                    NextGenSoftware.OASIS.API.Core.Configuration.HolonReplicationRoutes.DefaultPolicyBinding);
                Task<NextGenSoftware.OASIS.Common.OASISResult<IEnumerable<NextGenSoftware.OASIS.API.Core.Interfaces.IHolon>>> Deliver()
                    => copy.ApplyBoundCommittedHolonReplicaAsync(new NextGenSoftware.OASIS.API.Core.Interfaces.CommittedHolonReplicaRequest(
                        Guid.NewGuid(), route.SourceId, ProviderType.MongoDBOASIS, actor,
                        NextGenSoftware.OASIS.API.Core.Interfaces.ConditionalHolonOperation.Save, new[] { current },
                        saveChildren: false), identity);
                var held = (await copy.LoadHolonAsync(stopped.Id, loadChildren: false)).Result;
                var same = await Deliver();
                Assert.False(same.IsError, same.Message);
                current.VersionId = Guid.NewGuid();
                var other = await Deliver();
                Assert.Equal("COSMIC_REPLICA_LINEAGE_CONFLICT", other.ErrorCode);
                Assert.Equal(held.VersionId, (await copy.LoadHolonAsync(stopped.Id, loadChildren: false)).Result.VersionId);
            });
            await Step("an older waiting delivery does not make a record verified", async () =>
            {
                await Enrolled(records[1], "queued revision");
                await Plain(records[1].Id, "later unqueued revision");
                await Refill();
                Assert.Equal("queued revision", await Name(copy, records[1].Id));
                Assert.Contains(records[1].Id, (await Unfinished()).Records);
            });
            await Step("a held delivery closed by an operator leaves its record listed", async () =>
            {
                await Enrolled(records[2], "held revision");
                var held = await outbox.UpdateManyAsync(RowsFor(records[2].Id), new MongoDB.Bson.BsonDocument("$set",
                    new MongoDB.Bson.BsonDocument { { "AttemptCount", 1 }, { "NextAttemptUtcTicks", DateTime.MaxValue.Ticks } }));
                Assert.True(held.ModifiedCount > 0);
                await EmptyTheFileMark();
                await Refill();
                Assert.Contains(records[2].Id, (await Unfinished()).Records);
                await outbox.UpdateManyAsync(RowsFor(records[2].Id), new MongoDB.Bson.BsonDocument("$set",
                    new MongoDB.Bson.BsonDocument { { "DeliveryState", "Completed" }, { "CompletedAtUtcTicks", DateTime.UtcNow.Ticks } }));
                await Pass(copyHost);
                Assert.Contains(records[2].Id, (await Unfinished()).Records);
                Assert.NotEqual("held revision", await Name(copy, records[2].Id));
            });

            Docker("stop");
            await Step("a change is made on the copy while MongoDB is down", () => Enrolled(records[3], "changed on the copy"));
            Docker("start");
            await Step("a record with a change the copy has not passed back is listed", async () =>
            {
                var client = new MongoClient(uri);
                for (var attempt = 0; ; attempt++)
                {
                    try { await client.GetDatabase(database).ListCollectionNamesAsync(); break; }
                    catch when (attempt < 30) { await Task.Delay(2000); }
                }
                await Plain(records[3].Id, "changed on the main store");
                await Refill();
                Assert.Contains(records[3].Id, (await Unfinished()).Records);
                Assert.Equal("changed on the copy", await Name(copy, records[3].Id));
                Assert.Equal("changed on the main store", await Name(mongo, records[3].Id));

                // A refresh asked for directly, as when the change on the copy was made after the batch read its queue.
                await Plain(records[3].Id, "changed again on the main store");
                var current = (await mongo.LoadHolonAsync(records[3].Id, loadChildren: false)).Result;
                var held = (await copy.LoadHolonAsync(records[3].Id, loadChildren: false)).Result;
                Assert.True(current.Version > held.Version);
                using var session = ((NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.IHolonReplicaRefillTarget)copy)
                    .OpenRefillSession();
                var refreshed = await session.RefreshAsync(new NextGenSoftware.OASIS.API.Core.Interfaces.CommittedHolonReplicaRequest(
                        Guid.NewGuid(), "refill-test", ProviderType.MongoDBOASIS, actor,
                        NextGenSoftware.OASIS.API.Core.Interfaces.ConditionalHolonOperation.Save, new[] { current },
                        saveChildren: false), (await copy.CaptureStorageIdentityAsync()).Result, held.VersionId);
                Assert.Equal("COSMIC_REPLICA_LINEAGE_CONFLICT", refreshed.ErrorCode);
                Assert.Equal("changed on the copy", await Name(copy, records[3].Id));
            });
            await Step("deliveries are found by record", async () =>
            {
                await EmptyTheFileMark();
                await Enrolled(records[4], "waiting revision");
                var row = await outbox.Find(RowsFor(records[4].Id)).FirstAsync();
                // What the row lists is what its payload writes.
                Assert.Equal(
                    NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.HolonDeliveryOrdering
                        .Records(row["PayloadJson"].AsString, row["TargetId"].AsString).OrderBy(id => id),
                    row["Records"].AsBsonArray.Select(listed => Guid.Parse(listed["Id"].AsString)).OrderBy(id => id));
                var written = (await mongo.LoadHolonAsync(records[4].Id, loadChildren: false)).Result;
                var entry = row["Records"].AsBsonArray.Single(listed => listed["Id"].AsString == records[4].Id.ToString("D"));
                Assert.Equal(written.Version, entry["Version"].ToInt32());
                Assert.Equal(written.VersionId.ToString("D"), entry["VersionId"].AsString);
                var source = (NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.IHolonReplicaRefillSource)mongo;
                var found = await source.ReadRefillDeliveriesAsync(row["TargetId"].AsString, new[] { records[4].Id });
                Assert.NotEmpty(found);
                Assert.All(found, delivery => Assert.Contains(delivery.Records, record => record.Id == records[4].Id));
                Assert.Empty(await source.ReadRefillDeliveriesAsync(row["TargetId"].AsString, new[] { Guid.NewGuid() }));
            });
            await Step("past the limit on waiting, deliveries resume and the file stays incomplete", async () =>
            {
                await Pass(copyHost, maximumWaiting: 0);
                Assert.Equal("waiting revision", await Name(copy, records[4].Id));
                Assert.False((await Unfinished()).IsComplete);
            });
            await Step("taking over a run starts it from the beginning", async () =>
            {
                var file = (await copy.CaptureStorageIdentityAsync()).Result.BindingFingerprint;
                var filter = new MongoDB.Bson.BsonDocument("_id", new MongoDB.Bson.BsonDocument("$regex", file));
                await bindings.UpdateManyAsync(filter, new MongoDB.Bson.BsonDocument("$set", new MongoDB.Bson.BsonDocument
                {
                    { "Filled", false }, { "Unchecked", true }, { "RefillId", Guid.NewGuid().ToString("D") },
                    { "RefillAfter", "ffffffff-ffff-ffff-ffff-ffffffffffff" }, { "RefillCopyPhase", true }
                }));
                await Pass(copyHost, refill: false);
                var row = await bindings.Find(filter).SingleAsync();
                Assert.Equal(Guid.Empty.ToString("D"), row["RefillAfter"].AsString);
                Assert.False(row["RefillCopyPhase"].AsBoolean);
                Assert.False(row.Contains("RefillId"));
            });

            var passed = steps.Count(step => step.Failure == null);
            foreach (var step in steps)
                Console.WriteLine($"VERIFY|{(step.Failure == null ? "PASS" : "FAIL")}|{step.Name}|{step.Failure}");
            Assert.True(passed == steps.Count, $"{passed}/{steps.Count} verification steps pass: "
                + string.Join("; ", steps.Where(step => step.Failure != null).Select(step => step.Name)));
        }
        finally
        {
            await seedFile.DeActivateProviderAsync();
            await copy.DeActivateProviderAsync();
            folder.Delete(true);
            try { await new MongoClient(uri).DropDatabaseAsync(database); } catch (MongoException) { }
        }
    }
}
