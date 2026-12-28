using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.HyperDrive;

/// <summary>Cost figures for the refill queue reads and for queued saves, and the copy-back command, on a real MongoDB
/// replica set. Shares a collection with the outage tests, which stop that server.</summary>
[Collection("replica-mongo")]
public sealed class ReplicaRefillCostTests
{
    private static string Uri() => Environment.GetEnvironmentVariable("OASIS_OUTAGE_MONGO")
        ?? throw new InvalidOperationException("OASIS_OUTAGE_MONGO must name a disposable MongoDB replica set.");

    private sealed record ReadCost(int Operations, long Returned, long DocsExamined, long KeysExamined, long ReplyBytes);

    // The server's own profiler, on this test's database only.
    private static async Task<ReadCost> ProfileAsync(IMongoDatabase database, Func<Task> act)
    {
        await database.RunCommandAsync<BsonDocument>(new BsonDocument("profile", 0));
        await database.DropCollectionAsync("system.profile");
        await database.RunCommandAsync<BsonDocument>(new BsonDocument("profile", 2));
        try { await act(); }
        finally { await database.RunCommandAsync<BsonDocument>(new BsonDocument("profile", 0)); }
        var entries = await database.GetCollection<BsonDocument>("system.profile").Find(new BsonDocument {
            { "ns", database.DatabaseNamespace.DatabaseName + ".CosmicHolonOutbox" },
            { "op", new BsonDocument("$in", new BsonArray { "query", "getmore" }) } }).ToListAsync();
        long Sum(string name) => entries.Sum(entry => entry.GetValue(name, 0).ToInt64());
        return new ReadCost(entries.Count, Sum("nreturned"), Sum("docsExamined"), Sum("keysExamined"), Sum("responseLength"));
    }

    [Fact]
    [Trait("Category", "ReplicaRefillCost")]
    public async Task RefillBatchReadsAndQueuedSaveWorkAreMeasured()
    {
        const int saves = 200, batch = 10;
        var uri = Uri();
        var name = "cost_" + Guid.NewGuid().ToString("N");
        var folder = Directory.CreateTempSubdirectory("cost-");
        var mongo = new MongoDBOASIS(uri, name);
        var copy = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "copy.db")};Pooling=False");
        var database = new MongoClient(uri).GetDatabase(name);
        try
        {
            Assert.False((await mongo.ActivateProviderAsync()).IsError);
            Assert.False((await copy.ActivateProviderAsync()).IsError);
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(),
                  OASISHyperDriveConfig = new NextGenSoftware.OASIS.API.Core.Configuration.OASISHyperDriveConfig() } };
            var host = new ProviderManager(null, dna);
            host.RegisterProvider(mongo);
            host.RegisterProvider(copy);
            var both = new[] { mongo.ProviderType, copy.ProviderType };
            host.IsAutoFailOverEnabled = true;
            host.IsAutoReplicationEnabled = true;
            host.IsAutoLoadBalanceEnabled = false;
            Assert.False(host.SetAndReplaceAutoFailOverListForProviders(both.ToList()).IsError);
            Assert.False(host.SetAndReplaceAutoReplicationListForProviders(both.ToList()).IsError);
            var actor = Guid.NewGuid();
            NextGenSoftware.OASIS.API.Core.OASISRequestContext.CurrentAvatarId = actor;

            // Registers the file; nothing is delivered after this, so every save below stays queued.
            using (var worker = new HolonReplicationDeliveryHostedService(
                NullLogger<HolonReplicationDeliveryHostedService>.Instance, () => host, () => true, () => 1))
                await worker.DeliverAsync(CancellationToken.None);

            var holons = new HolonManager(mongo, dna, host);
            var saving = Stopwatch.StartNew();
            for (var index = 0; index < saves; index++)
            {
                var saved = await holons.SaveHolonAsync(new Holon { Name = "queued " + index,
                    Description = new string('x', 2000) }, actor);
                Assert.False(saved.IsError, saved.Message);
            }
            saving.Stop();

            var queue = database.GetCollection<BsonDocument>("CosmicHolonOutbox");
            var rows = await queue.Find(new BsonDocument()).Sort(new BsonDocument("Sequence", 1)).ToListAsync();
            Assert.Equal(saves, rows.Count);
            var targetId = rows[0]["TargetId"].AsString;
            var wanted = rows.Take(batch).Select(row => Guid.Parse(row["Records"][0]["Id"].AsString)).ToList();

            // RF-3 before: the read the refill made until rows listed their records, repeated here as it was.
            var before = await ProfileAsync(database, async () => await queue.Find(new BsonDocument {
                    { "TargetId", targetId }, { "DeliveryState", new BsonDocument("$ne", "Completed") } })
                .Sort(new BsonDocument("Sequence", 1)).Limit(10001).ToListAsync());
            // After: the current read for one batch of records.
            IReadOnlyList<HolonReplicaRefillDelivery> found = null;
            var after = await ProfileAsync(database, async () =>
                found = await mongo.ReadRefillDeliveriesAsync(targetId, wanted));
            Console.WriteLine($"REFILL_COST|RF-3|queued={saves}|batch={batch}|before={before}|after={after}");
            Assert.Equal(batch, found.Count);
            Assert.Equal(saves, before.Returned);
            Assert.Equal(batch, after.Returned);
            Assert.True(after.ReplyBytes < before.ReplyBytes, "A batch read should return fewer bytes than the whole queue.");

            // RF-10: a queued save no longer parses its own payload again. That removed step is timed on the real
            // queued payloads; the old build is not here, so whole saves cannot be compared before and after.
            var payloads = rows.Select(row => row["PayloadJson"].AsString).ToList();
            void ParseAgain()
            {
                foreach (var payload in payloads)
                {
                    var delivery = CommittedHolonReplicaPayload.ReadForTarget(payload, targetId);
                    Assert.NotEmpty(HolonGraphWritePlan.Create(delivery.Roots, delivery.SaveChildren, delivery.Recursive,
                        delivery.MaxChildDepth, 0).Nodes);
                }
            }
            ParseAgain();
            const int rounds = 5;
            var parsing = Stopwatch.StartNew();
            for (var round = 0; round < rounds; round++) ParseAgain();
            parsing.Stop();
            Console.WriteLine($"REFILL_COST|RF-10|removedParseMsPerSave={parsing.Elapsed.TotalMilliseconds / (rounds * saves):F4}"
                + $"|removedParseBytesPerSave={payloads.Average(payload => (double)Encoding.UTF8.GetByteCount(payload)):F0}"
                + $"|wholeSaveMsNow={saving.Elapsed.TotalMilliseconds / saves:F2}");
        }
        finally
        {
            await mongo.DeActivateProviderAsync();
            await copy.DeActivateProviderAsync();
            folder.Delete(true);
            await new MongoClient(uri).DropDatabaseAsync(name);
        }
    }

    [Fact]
    [Trait("Category", "ReplicaRefillCost")]
    public async Task CopyBackCommandListsThenCopiesARecordThatIsOnlyOnTheCopy()
    {
        var uri = Uri();
        var name = "copyback_" + Guid.NewGuid().ToString("N");
        var folder = Directory.CreateTempSubdirectory("copyback-");
        var connection = $"Data Source={Path.Combine(folder.FullName, "copy.db")};Pooling=False";
        var mongo = new MongoDBOASIS(uri, name);
        var copy = new SQLLiteDBOASIS(connection);
        var previousDna = Environment.GetEnvironmentVariable("OASIS_DNA_JSON");
        try
        {
            Assert.False((await mongo.ActivateProviderAsync()).IsError);
            Assert.False((await copy.ActivateProviderAsync()).IsError);
            var actor = Guid.NewGuid();
            var record = new Holon { Id = Guid.NewGuid(), Name = "only on the copy" };
            var written = await ((IConditionalHolonStorageProvider)copy).ExecuteConditionalHolonWriteAsync(
                new ConditionalHolonWriteRequest(new ConditionalHolonWrite(Guid.NewGuid(), actor, ProviderType.SQLLiteDBOASIS,
                    new[] { new HolonWriteCondition(record.Id, null) }), ConditionalHolonOperation.Save,
                    new IHolon[] { record }, saveChildren: false));
            Assert.False(written.IsError, written.Message);

            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { StorageProviders = new StorageProviderSettings
            {
                MongoDBOASIS = new MongoDBOASISProviderSettings { ConnectionString = uri, DBName = name },
                SQLLiteDBOASIS = new SQLLiteDBOASISSettings { ConnectionString = connection }
            } } };
            var request = new ReplicaRefillCopyBackCommand.Request(actor,
                ReplicaBaselineRepairCommand.StoreIdentity(uri, name),
                ReplicaBaselineRepairCommand.SqliteStoreIdentity(connection), false, 100, 50, Guid.Empty);
            async Task<string> OnMongo() => (await mongo.LoadHolonAsync(record.Id, loadChildren: false)).Result?.Name;

            var listed = await ReplicaRefillCopyBackCommand.ExecuteAsync(dna, request);
            Assert.Contains(record.Id, listed.MissingIds);
            Assert.Equal(0, listed.Copied);
            Assert.Null(await OnMongo());

            var applied = await ReplicaRefillCopyBackCommand.ExecuteAsync(dna,
                request with { Apply = true, ConfirmedIds = new[] { record.Id } });
            Assert.Empty(applied.Failed);
            Assert.Equal(1, applied.Copied);
            Assert.Equal(record.Name, await OnMongo());

            // The shell entry point, with its request file and host DNA.
            var file = Path.Combine(folder.FullName, "request.json");
            await System.IO.File.WriteAllBytesAsync(file, JsonSerializer.SerializeToUtf8Bytes(request));
            Environment.SetEnvironmentVariable("OASIS_DNA_JSON", Newtonsoft.Json.JsonConvert.SerializeObject(dna));
            Assert.Equal(0, await ReplicaRefillCopyBackCommand.RunAsync(new[] { "--cosmic-refill-copy-back", file }));
        }
        finally
        {
            Environment.SetEnvironmentVariable("OASIS_DNA_JSON", previousDna);
            await mongo.DeActivateProviderAsync();
            await copy.DeActivateProviderAsync();
            folder.Delete(true);
            await new MongoClient(uri).DropDatabaseAsync(name);
        }
    }
}
