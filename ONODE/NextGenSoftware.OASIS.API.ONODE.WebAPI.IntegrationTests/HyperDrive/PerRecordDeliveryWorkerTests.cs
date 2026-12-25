using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.HyperDrive;

/// <summary>The real WEB4 delivery worker over a throwaway MongoDB and a SQLite replica: a delayed delivery stops its whole
/// route unless per-record delivery is switched on from a sequence at or before it.</summary>
public sealed class PerRecordDeliveryWorkerTests
{
    [Fact]
    [Trait("Category", "UnseenReplicaRecord")]
    public async Task DelayedRouteStaysStoppedUntilPerRecordDeliveryCoversIt()
    {
        var uri = Environment.GetEnvironmentVariable("OASIS_UNSEEN_REPLICA_MONGO")
            ?? throw new InvalidOperationException("OASIS_UNSEEN_REPLICA_MONGO must name a disposable MongoDB replica set.");
        var database = "per_record_" + Guid.NewGuid().ToString("N");
        var folder = Directory.CreateTempSubdirectory("per-record-");
        var source = new MongoDBOASIS(uri, database);
        var target = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "replica.db")};Pooling=False");
        try
        {
            Assert.False((await source.ActivateProviderAsync()).IsError);
            Assert.False((await target.ActivateProviderAsync()).IsError);
            var providers = new ProviderManager(null, new OASISDNA());
            providers.RegisterProvider(source);
            providers.RegisterProvider(target);
            var sourceStorage = await HolonReplicationRouteBinding.CapturePinnedAsync(source, CancellationToken.None);
            var targetStorage = await HolonReplicationRouteBinding.CapturePinnedAsync(target, CancellationToken.None);
            var route = new HolonReplicationRouteBinding(sourceStorage, targetStorage,
                new CommittedOwnerReplicationPolicy().BindingIdentity);
            var enrollment = new HolonReplicationEnrollment(route.SourceId, new[] { route.TargetId }, sourceStorage, new[] { route });
            var actor = Guid.NewGuid();

            async Task<IHolon> Write(string name)
            {
                var holon = new Holon { Id = Guid.NewGuid(), Name = name };
                var written = await ((IAtomicHolonReplicationStorageProvider)source).ExecuteReplicatingHolonWriteAsync(
                    new ConditionalHolonWriteRequest(new ConditionalHolonWrite(Guid.NewGuid(), actor, ProviderType.MongoDBOASIS,
                        new[] { new HolonWriteCondition(holon.Id, null) }), ConditionalHolonOperation.Save, new IHolon[] { holon },
                        saveChildren: false), enrollment);
                Assert.False(written.IsError, written.Message);
                return written.Result.Single();
            }
            async Task<bool> Replicated(IHolon record)
                => (await target.LoadHolonAsync(record.Id, loadChildren: false)).Result != null;

            var delayed = await Write("delayed");
            var outbox = source.GetBoundHolonReplicationOutbox(sourceStorage).Result;
            var claim = (await outbox.ClaimNextAsync(route.TargetId, "test", TimeSpan.FromMinutes(1))).Result;
            Assert.False((await outbox.FinishAsync(claim, HolonDeliveryOutcome.Retry, "TEST_RETRY", "delayed",
                DateTime.UtcNow.AddMinutes(10))).IsError);
            var behind = await Write("behind the delayed one");

            async Task Deliver(long from)
            {
                using var worker = new HolonReplicationDeliveryHostedService(
                    NullLogger<HolonReplicationDeliveryHostedService>.Instance, () => providers, () => true, () => from);
                await worker.DeliverAsync(CancellationToken.None);
            }

            await Deliver(0);
            Assert.False(await Replicated(behind), "off by default");
            await Deliver(claim.Sequence + 1);
            Assert.False(await Replicated(behind), "a delivery from before the sequence keeps its route in strict order");
            await Deliver(claim.Sequence);
            Assert.True(await Replicated(behind), "an unrelated record passes once the route is covered");
            Assert.False(await Replicated(delayed), "the delayed delivery is not due yet");
            Console.WriteLine("UNSEEN_REPLICA|WEB4 worker|PASS");
        }
        finally
        {
            await source.DeActivateProviderAsync();
            await target.DeActivateProviderAsync();
            folder.Delete(true);
            await new MongoClient(uri).DropDatabaseAsync(database);
        }
    }
}
