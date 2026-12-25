using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.MongoOASIS.IntegrationTests;

public sealed class RefusedRecordEnrolmentTests
{
    private const string Conflict = "COSMIC_REPLICA_LINEAGE_CONFLICT";

    [Fact]
    [Trait("Category", "UnseenReplicaRecord")]
    public async Task ARefusedRecordIsEnrolledByTheBackfillAndThenCarriesOn()
    {
        var uri = Environment.GetEnvironmentVariable("OASIS_UNSEEN_REPLICA_MONGO")
            ?? throw new InvalidOperationException("OASIS_UNSEEN_REPLICA_MONGO must name a disposable MongoDB replica set.");
        var database = "refused_enrolment_" + Guid.NewGuid().ToString("N");
        var folder = Directory.CreateTempSubdirectory("refused-enrolment-");
        var source = new MongoDBOASIS.MongoDBOASIS(uri, database);
        var target = new SQLLiteDBOASIS.SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "target.db")};Pooling=False");
        try
        {
            Assert.False((await source.ActivateProviderAsync()).IsError);
            Assert.False((await target.ActivateProviderAsync()).IsError);
            var actor = Guid.NewGuid();
            var targetId = "target-" + Guid.NewGuid().ToString("N");
            var enrollment = new HolonReplicationEnrollment("hyperdrive-source:" + ProviderType.MongoDBOASIS, new[] { targetId });

            async Task<IHolon> Write(IHolon value, IHolon predecessor)
            {
                var expected = predecessor == null ? (Guid?)null
                    : CosmicConcurrency.GetProviderRevisionId(predecessor, ProviderType.MongoDBOASIS);
                var result = await ((IAtomicHolonReplicationStorageProvider)source).ExecuteReplicatingHolonWriteAsync(
                    new ConditionalHolonWriteRequest(new ConditionalHolonWrite(Guid.NewGuid(), actor, ProviderType.MongoDBOASIS,
                        new[] { new HolonWriteCondition(value.Id, expected) }), ConditionalHolonOperation.Save, new[] { value },
                        saveChildren: false), enrollment);
                Assert.False(result.IsError, result.Message);
                return result.Result.Single();
            }
            async Task<IHolon> Edit(IHolon current, string name)
            {
                var edit = StoredRecordJson.Project<Holon>(current);
                edit.Name = name;
                return await Write(edit, current);
            }

            var outbox = source.GetHolonReplicationOutbox().Result;
            async Task<HolonDeliveryOutcome?> Deliver()
            {
                var claim = (await outbox.ClaimNextAsync(targetId, "worker", TimeSpan.FromMinutes(1))).Result;
                if (claim == null) return null;
                var delivery = CommittedHolonReplicaPayload.ReadForTarget(claim.PayloadJson, targetId);
                var applied = await target.ApplyCommittedHolonReplicaAsync(new CommittedHolonReplicaRequest(claim.OperationId,
                    delivery.SourceId, delivery.SourceAuthority, delivery.ActorId, ConditionalHolonOperation.Save, delivery.Roots,
                    saveChildren: false));
                var outcome = applied.IsError ? HolonDeliveryOutcome.ReconciliationRequired : HolonDeliveryOutcome.Completed;
                Assert.True(!applied.IsError || applied.ErrorCode == Conflict, applied.Message);
                Assert.False((await outbox.FinishAsync(claim, outcome, applied.IsError ? Conflict : null,
                    applied.IsError ? applied.Message : null)).IsError);
                return outcome;
            }

            // A record older than replication: its creation was never queued, so its first queued write is version 2.
            var old = new Holon { Id = Guid.NewGuid(), Name = "older than sync" };
            var created = await ((IConditionalHolonStorageProvider)source).ExecuteConditionalHolonWriteAsync(
                new ConditionalHolonWriteRequest(new ConditionalHolonWrite(Guid.NewGuid(), actor, ProviderType.MongoDBOASIS,
                    new[] { new HolonWriteCondition(old.Id, null) }), ConditionalHolonOperation.Save, new IHolon[] { old },
                    saveChildren: false));
            Assert.False(created.IsError, created.Message);
            var second = await Edit(created.Result.Single(), "second");
            Assert.Equal(HolonDeliveryOutcome.ReconciliationRequired, await Deliver());
            var third = await Edit(second, "third");
            Assert.Null(await Deliver());

            var undelivered = await source.ReadUndeliveredRecordsAsync();
            Assert.Contains(old.Id, undelivered.Refused);
            var options = new ReplicaBackfillOptions(actor, "hyperdrive-source:" + ProviderType.MongoDBOASIS,
                ProviderType.MongoDBOASIS, ProviderType.SQLLiteDBOASIS, DateTime.UtcNow.AddDays(-1), true, 100, TimeSpan.Zero,
                Guid.Empty, new[] { old.Id });
            var run = await ReplicaBackfill.RunAsync(options, source.ReadHolonIdsAfterAsync, source, target, default,
                undelivered.Awaiting, undelivered.Refused,
                (id, version, token) => source.RetireEnrolledAsync(id, version, actor, token));
            Assert.Equal(1, run.Copied);
            Assert.Empty(run.Failed);
            Assert.DoesNotContain(old.Id, (await source.ReadUndeliveredRecordsAsync()).Refused);

            await Edit(third, "fourth");
            Assert.Equal(HolonDeliveryOutcome.Completed, await Deliver());
            Assert.Equal("fourth", (await target.LoadHolonAsync(old.Id, loadChildren: false)).Result.Name);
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
