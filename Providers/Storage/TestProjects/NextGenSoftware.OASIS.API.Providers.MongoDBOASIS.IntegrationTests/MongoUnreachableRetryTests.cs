using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using SqliteProvider = NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.IntegrationTests;

/// <summary>A real SQLite outbox delivering to a real MongoDB that this test stops and starts. The clock is moved
/// forward, so hours and days of retries need no waiting. Needs a disposable replica set in a Docker container.</summary>
[TestClass]
public sealed class MongoUnreachableRetryTests
{
    private sealed class MovableClock : IHyperDriveClock
    {
        public DateTime UtcNow { get; set; } = DateTime.UtcNow;
    }

    [DataTestMethod]
    [TestCategory("Outage")]
    [DataRow(1)]
    [DataRow(72)]
    public async Task NewDeliveryOutlastsTheOutageAndOneAlreadyWaitingIsStillHeld(int hoursDown)
    {
        var uri = Environment.GetEnvironmentVariable("OASIS_OUTAGE_MONGO")
            ?? throw new InvalidOperationException("OASIS_OUTAGE_MONGO must name a disposable MongoDB replica set.");
        var container = Environment.GetEnvironmentVariable("OASIS_OUTAGE_MONGO_CONTAINER")
            ?? throw new InvalidOperationException("OASIS_OUTAGE_MONGO_CONTAINER must name the container this test stops.");
        var folder = Directory.CreateTempSubdirectory("unreachable-");
        var mongo = new MongoDBOASIS(new MongoUrlBuilder(uri)
            { ServerSelectionTimeout = TimeSpan.FromMilliseconds(250) }.ToString(), "unreachable_" + Guid.NewGuid().ToString("N"));
        var stopped = false;

        void Docker(string command)
        {
            using var process = Process.Start("docker", command + " " + container);
            process.WaitForExit();
            Assert.AreEqual(0, process.ExitCode, "docker " + command + " failed.");
        }

        try
        {
            var activated = await mongo.ActivateProviderAsync();
            Assert.IsFalse(activated.IsError, activated.Message);
            var destination = await ((ICosmicStorageIdentityProvider)mongo).CaptureStorageIdentityAsync();
            Assert.IsFalse(destination.IsError, destination.Message);
            var actor = Guid.NewGuid();
            var policy = new HolonReplicationActorGrant(new[] { actor }, DateTime.UtcNow.AddDays(1));

            // One saved record with its queued delivery, in its own SQLite file.
            async Task<Delivery> Queue(string name)
            {
                var connection = $"Data Source={Path.Combine(folder.FullName, name + ".db")};Pooling=False";
                using var sqlite = new SqliteProvider(connection);
                var started = await sqlite.ActivateProviderAsync();
                Assert.IsFalse(started.IsError, started.Message);
                var source = await sqlite.CaptureStorageIdentityAsync();
                Assert.IsFalse(source.IsError, source.Message);
                var route = new HolonReplicationRouteBinding(source.Result, destination.Result, policy.BindingIdentity);
                var enrollment = new HolonReplicationEnrollment(route.SourceId, new[] { route.TargetId }, source.Result, new[] { route });
                var record = new Holon { Id = Guid.NewGuid(), Name = name };
                var write = new ConditionalHolonWrite(Guid.NewGuid(), actor, source.Result.Authority,
                    new[] { new HolonWriteCondition(record.Id, null) });
                var saved = await sqlite.ExecuteReplicatingHolonWriteAsync(
                    new ConditionalHolonWriteRequest(write, ConditionalHolonOperation.Save, new[] { record }, saveChildren: false), enrollment);
                Assert.IsTrue(!saved.IsError && saved.IsSaved, saved.Message);
                var target = new CommittedHolonReplicaTarget(route.TargetId, mongo, destination.Result.Authority, route.SourceId,
                    source.Result.Authority, policy, "unreachable-retry", Guid.NewGuid(), policy.BindingIdentity, destination.Result);
                var clock = new MovableClock();
                var outbox = new SqliteHolonReplicationOutbox(connection, clock);
                return new Delivery(connection, record.Id, route.TargetId, clock, outbox,
                    new HolonOutboxDispatcher(outbox, new[] { target }, "unreachable-retry", clock));
            }

            var fresh = await Queue("queued-under-the-rule");
            var waiting = await Queue("already-waiting");
            // What the earlier rule left behind: one failed attempt, its plain message, still pending.
            var claim = await waiting.Outbox.ClaimNextAsync(waiting.TargetId, "earlier-worker", TimeSpan.FromMinutes(2));
            Assert.IsNotNull(claim.Result, claim.Message);
            var finished = await waiting.Outbox.FinishAsync(claim.Result, HolonDeliveryOutcome.Retry,
                "COSMIC_REPLICA_WRITE_FAILED", "The replica was not available.", waiting.Clock.UtcNow.AddSeconds(1));
            Assert.IsTrue(finished.Result, finished.Message);

            Docker("stop");
            stopped = true;

            var began = fresh.Clock.UtcNow;
            while (fresh.Clock.UtcNow - began < TimeSpan.FromHours(hoursDown))
            {
                await fresh.MoveToRetryTime();
                var attempted = await fresh.Dispatcher.DispatchOnceAsync(fresh.TargetId, 1);
                Assert.IsFalse(attempted.IsError, attempted.Message);
                Assert.AreEqual(1, attempted.Result.DeferredCount, string.Join("; ", attempted.InnerMessages));
            }
            Assert.IsTrue(await fresh.Number("AttemptCount") > 10);
            Assert.AreEqual("Pending", await fresh.Text("DeliveryState"));
            StringAssert.EndsWith(await fresh.Text("LastErrorMessage"), " [refused=0]");

            for (var attempt = 2; attempt <= 10; attempt++)
            {
                await waiting.MoveToRetryTime();
                var attempted = await waiting.Dispatcher.DispatchOnceAsync(waiting.TargetId, 1);
                Assert.IsFalse(attempted.IsError, attempted.Message);
                Assert.AreEqual(attempt < 10 ? 1 : 0, attempted.Result.DeferredCount);
                Assert.AreEqual(attempt < 10 ? 0 : 1, attempted.Result.ReconciliationCount);
            }
            Assert.AreEqual("ReconciliationRequired", await waiting.Text("DeliveryState"));
            StringAssert.StartsWith(await waiting.Text("LastErrorMessage"), "Attempt limit reached.");

            Docker("start");
            stopped = false;
            // The server takes a moment to accept writes again; attempts made meanwhile must stay queued.
            var deadline = DateTime.UtcNow.AddMinutes(2);
            while (await fresh.Text("DeliveryState") != "Completed")
            {
                Assert.IsTrue(DateTime.UtcNow < deadline, "Not delivered after MongoDB returned: " + await fresh.Text("LastErrorMessage"));
                Assert.AreEqual("Pending", await fresh.Text("DeliveryState"));
                await fresh.MoveToRetryTime();
                var attempted = await fresh.Dispatcher.DispatchOnceAsync(fresh.TargetId, 1);
                Assert.IsFalse(attempted.IsError, attempted.Message);
                await Task.Delay(500);
            }
            var copied = await mongo.LoadHolonAsync(fresh.RecordId, loadChildren: false);
            Assert.IsFalse(copied.IsError, copied.Message);
            Assert.AreEqual("queued-under-the-rule", copied.Result.Name);

            // The held delivery stays held and is not sent.
            waiting.Clock.UtcNow = waiting.Clock.UtcNow.AddDays(1);
            var held = await waiting.Dispatcher.DispatchOnceAsync(waiting.TargetId, 1);
            Assert.IsFalse(held.IsError, held.Message);
            Assert.AreEqual(0, held.Result.ClaimedCount);
            Assert.AreEqual("ReconciliationRequired", await waiting.Text("DeliveryState"));
            Assert.IsNull((await mongo.LoadHolonAsync(waiting.RecordId, loadChildren: false)).Result);
        }
        finally
        {
            if (stopped) Docker("start");
            await mongo.DeActivateProviderAsync();
            folder.Delete(recursive: true);
        }
    }

    private sealed record Delivery(string Connection, Guid RecordId, string TargetId, MovableClock Clock,
        SqliteHolonReplicationOutbox Outbox, HolonOutboxDispatcher Dispatcher)
    {
        // Each file holds exactly one delivery.
        private async Task<object?> Read(string column)
        {
            await using var connection = new SqliteConnection(Connection);
            await connection.OpenAsync();
            await using var query = connection.CreateCommand();
            query.CommandText = $"SELECT {column} FROM CosmicHolonOutbox";
            return await query.ExecuteScalarAsync();
        }

        public async Task<string> Text(string column) => Convert.ToString(await Read(column)) ?? "";
        public async Task<long> Number(string column) => Convert.ToInt64(await Read(column));

        public async Task MoveToRetryTime()
        {
            var due = await Number("NextAttemptUtcTicks");
            if (due > Clock.UtcNow.Ticks) Clock.UtcNow = new DateTime(due, DateTimeKind.Utc);
        }
    }
}
