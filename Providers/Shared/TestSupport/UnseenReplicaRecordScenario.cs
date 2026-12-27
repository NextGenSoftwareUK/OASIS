#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

/// <summary>
/// Delivery refuses a later version of a record a replica has never seen; the operator backfill enrols it. Run against a real SQLite source and a real MongoDB, SQLite or Neo4j target.
/// </summary>
public static class UnseenReplicaRecordScenario
{
    private const string Conflict = "COSMIC_REPLICA_LINEAGE_CONFLICT";
    private const ProviderType SourceType = ProviderType.SQLLiteDBOASIS;

    public static async Task RunAsync(IOASISStorageProvider target, ProviderType targetType)
    {
        var folder = Directory.CreateTempSubdirectory("unseen-replica-");
        var source = new NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.SQLLiteDBOASIS(
            $"Data Source={Path.Combine(folder.FullName, "source.db")};Pooling=False");
        var sourceId = "unseen-replica-source-" + Guid.NewGuid().ToString("N");
        var actor = Guid.NewGuid();
        try
        {
            Succeeded(await source.ActivateProviderAsync(), "activate source");
            Succeeded(await target.ActivateProviderAsync(), "activate target");

            // Created after replication was switched on: it copies normally from version 1.
            var fresh = await WriteAsync(source, SourceType, actor, New(), null);
            Succeeded(await ApplyAsync(target, sourceId, actor, fresh), "a new record at version 1");

            // Created and edited before the target ever saw it: delivery refuses it and reports why.
            var first = await WriteAsync(source, SourceType, actor, New(), null);
            var second = await EditAsync(source, actor, first, "second");
            Refused(await ApplyAsync(target, sourceId, actor, second), "a later version of a record the replica has never seen");

            // A hard delete of a never-seen record has nothing to remove and is reported.
            var gone = await WriteAsync(source, SourceType, actor, New(), null);
            var goneSoft = await WriteAsync(source, SourceType, actor, Copy(gone), gone, ConditionalHolonOperation.SoftDelete);
            var goneHard = await WriteAsync(source, SourceType, actor, Copy(goneSoft), goneSoft, ConditionalHolonOperation.HardDelete);
            Refused(await ApplyAsync(target, sourceId, actor, goneHard, ConditionalHolonOperation.HardDelete),
                "a hard delete of a record the replica has never seen");

            // The target writes a batch of its own first; its parent receipt must not block enrolment.
            var batched = New();
            Succeeded(await ((IConditionalHolonUnitOfWorkStorageProvider)target).ExecuteConditionalHolonUnitOfWorkAsync(
                new ConditionalHolonUnitOfWorkRequest(new ConditionalHolonWrite(Guid.NewGuid(), actor, targetType,
                    new[] { new HolonWriteCondition(batched.Id, null) }),
                    new[] { new ConditionalHolonUnitOfWorkEntry(batched, ConditionalHolonOperation.Save) })), "a batch on the target");

            // The operator's dry run lists it, nothing is copied until its id is confirmed, and then it carries on.
            Task<IReadOnlyList<Guid>> List(Guid after, int take, System.Threading.CancellationToken token)
                => Task.FromResult<IReadOnlyList<Guid>>(after == Guid.Empty ? new[] { second.Id } : Array.Empty<Guid>());
            var options = new ReplicaBackfillOptions(actor, sourceId, SourceType, targetType, DateTime.UtcNow,
                Apply: false, Limit: 10, Pause: TimeSpan.Zero, After: Guid.Empty);
            var dry = await ReplicaBackfill.RunAsync(options, List, source, target);
            Require(dry.MissingIds.Single() == second.Id && dry.Copied == 0 && dry.Warning != null, "a dry run lists and warns");
            var other = await ReplicaBackfill.RunAsync(options with { Apply = true, ConfirmedIds = new[] { Guid.NewGuid() } },
                List, source, target);
            Require(other.Copied == 0 && other.Failed.Count == 0, "an unconfirmed record is not copied");
            var confirmed = options with { Apply = true, ConfirmedIds = new[] { second.Id } };
            var run = await ReplicaBackfill.RunAsync(confirmed, List, source, target);
            Require(run.Copied == 1 && run.Failed.Count == 0 && run.Finished,
                "the backfill copies the confirmed record: " + string.Join(",", run.Failed.Select(failure => failure.Code)));
            var rerun = await ReplicaBackfill.RunAsync(confirmed, List, source, target);
            Require(rerun.Present == 1 && rerun.Copied == 0, "a repeated run copies nothing");
            var third = await EditAsync(source, actor, second, "third");
            Succeeded(await ApplyAsync(target, sourceId, actor, third), "the next revision after enrolment");
            var fourth = await EditAsync(source, actor, third, "fourth");
            var fifth = await EditAsync(source, actor, fourth, "fifth");
            Refused(await ApplyAsync(target, sourceId, actor, fifth), "a skipped revision");

            // A record the target wrote itself, then removed, is never taken back by delivery.
            var removed = New();
            var written = await WriteAsync(target, targetType, actor, Copy(removed), null);
            var softened = await WriteAsync(target, targetType, actor, Copy(written), written, ConditionalHolonOperation.SoftDelete);
            await WriteAsync(target, targetType, actor, Copy(softened), softened, ConditionalHolonOperation.HardDelete);
            var again = await EditAsync(source, actor, await WriteAsync(source, SourceType, actor, Copy(removed), null), "source");
            Refused(await ApplyAsync(target, sourceId, actor, again), "a record the target removed itself");

            await StrictOrderByDefaultAsync(target, targetType, actor);
            await HeldRecordStopsOnlyItsOwnWritesAsync(target, targetType, actor);

            Console.WriteLine($"UNSEEN_REPLICA|{targetType}|PASS");
        }
        finally
        {
            await source.DeActivateProviderAsync();
            await target.DeActivateProviderAsync();
            folder.Delete(true);
        }
    }

    /// <summary>The setting off (0), or starting after the route's head: the engine's own outbox claims strictly in
    /// sequence, so a delayed or held head stops every later obligation.</summary>
    private static async Task StrictOrderByDefaultAsync(IOASISStorageProvider provider, ProviderType type, Guid actor)
    {
        var (targetId, _, _) = await ThreeObligationsAsync(provider, type, actor);
        var outbox = Outbox(provider);
        Require(((IPerRecordDeliveryOutbox)outbox).PerRecordDeliveryFromSequence == 0, "per-record delivery is off by default");

        var head = await ClaimAsync(outbox, targetId);
        Require(await ClaimAsync(outbox, targetId) == null, "nothing passes a leased head with the setting off");
        Succeeded(await outbox.FinishAsync(head, HolonDeliveryOutcome.Retry, "TEST_RETRY", "delayed by the test",
            DateTime.UtcNow.AddMinutes(10)), "delay");
        Require(await ClaimAsync(outbox, targetId) == null, "nothing passes a delayed head with the setting off");
        ((IPerRecordDeliveryOutbox)outbox).PerRecordDeliveryFromSequence = head.Sequence + 1;
        Require(await ClaimAsync(outbox, targetId) == null, "nothing passes a head older than the configured sequence");
        ((IPerRecordDeliveryOutbox)outbox).PerRecordDeliveryFromSequence = head.Sequence;
        var passing = await ClaimAsync(outbox, targetId);
        Require(passing != null && passing.Sequence > head.Sequence, "an unrelated record passes a delayed head once covered");

        var (heldTarget, _, _) = await ThreeObligationsAsync(provider, type, actor);
        var strict = Outbox(provider);
        var first = await ClaimAsync(strict, heldTarget);
        Succeeded(await strict.FinishAsync(first, HolonDeliveryOutcome.ReconciliationRequired, "TEST_HELD", "held by the test"), "hold");
        Require(await ClaimAsync(strict, heldTarget) == null, "nothing passes a held head with the setting off");
        ((IPerRecordDeliveryOutbox)strict).PerRecordDeliveryFromSequence = first.Sequence + 1;
        Require(await ClaimAsync(strict, heldTarget) == null, "a delivery held before the sequence keeps its route stopped");
    }

    /// <summary>The setting on: a held record blocks its later writes and no other record.</summary>
    private static async Task HeldRecordStopsOnlyItsOwnWritesAsync(IOASISStorageProvider provider, ProviderType type, Guid actor)
    {
        var (targetId, held, other) = await ThreeObligationsAsync(provider, type, actor);
        var outbox = Outbox(provider);
        ((IPerRecordDeliveryOutbox)outbox).PerRecordDeliveryFromSequence = 1;
        bool Names(HolonDeliveryClaim claim, IHolon record)
            => claim != null && HolonDeliveryOrdering.Records(claim.PayloadJson, targetId).Contains(record.Id);

        var first = await ClaimAsync(outbox, targetId);
        Require(Names(first, held), "the oldest obligation is claimed first");
        Succeeded(await outbox.FinishAsync(first, HolonDeliveryOutcome.ReconciliationRequired, "TEST_HELD", "held by the test"), "hold");
        var second = await ClaimAsync(outbox, targetId);
        Require(Names(second, other), "an unrelated record passes a held one");
        Require(await ClaimAsync(outbox, targetId) == null, "a later write of the held record waits");
        Succeeded(await outbox.FinishAsync(second, HolonDeliveryOutcome.Completed), "complete");
        Require(await ClaimAsync(outbox, targetId) == null, "the held record still blocks its own later write");
    }

    /// <summary>A record, an unrelated record, then a later write of the first, all owed to one new target.</summary>
    private static async Task<(string TargetId, IHolon First, IHolon Other)> ThreeObligationsAsync(IOASISStorageProvider provider,
        ProviderType type, Guid actor)
    {
        var targetId = "ordering-" + Guid.NewGuid().ToString("N");
        var enrollment = new HolonReplicationEnrollment("ordering-source-" + Guid.NewGuid().ToString("N"), new[] { targetId });
        async Task<IHolon> Replicated(IHolon value, IHolon predecessor)
        {
            var expected = predecessor == null ? (Guid?)null : CosmicConcurrency.GetProviderRevisionId(predecessor, type);
            var result = await ((IAtomicHolonReplicationStorageProvider)provider).ExecuteReplicatingHolonWriteAsync(
                new ConditionalHolonWriteRequest(new ConditionalHolonWrite(Guid.NewGuid(), actor, type,
                    new[] { new HolonWriteCondition(value.Id, expected) }), ConditionalHolonOperation.Save, new[] { value }, saveChildren: false),
                enrollment);
            Succeeded(result, $"replicated save on {type}");
            return result.Result.Single();
        }

        var first = await Replicated(New(), null);
        var other = await Replicated(New(), null);
        var later = Copy(first);
        later.Name = "later write of the first record";
        await Replicated(later, first);
        return (targetId, first, other);
    }

    private static IHolonReplicationOutbox Outbox(IOASISStorageProvider provider)
        => ((IHolonReplicationOutboxSource)provider).GetHolonReplicationOutbox().Result;

    private static async Task<HolonDeliveryClaim> ClaimAsync(IHolonReplicationOutbox outbox, string targetId)
    {
        var claimed = await outbox.ClaimNextAsync(targetId, "ordering-worker", TimeSpan.FromMinutes(1));
        Succeeded(claimed, "claim");
        return claimed.Result;
    }

    private static Holon New() => new() { Id = Guid.NewGuid(), Name = "unseen replica record" };
    private static Holon Copy(IHolon value) => StoredRecordJson.Project<Holon>(value);

    private static Task<IHolon> EditAsync(IOASISStorageProvider source, Guid actor, IHolon current, string name)
    {
        var edit = Copy(current);
        edit.Name = name;
        return WriteAsync(source, SourceType, actor, edit, current);
    }

    private static async Task<IHolon> WriteAsync(IOASISStorageProvider provider, ProviderType type, Guid actor, IHolon value,
        IHolon predecessor, ConditionalHolonOperation operation = ConditionalHolonOperation.Save)
    {
        var expected = predecessor == null ? (Guid?)null : CosmicConcurrency.GetProviderRevisionId(predecessor, type);
        var result = await ((IConditionalHolonStorageProvider)provider).ExecuteConditionalHolonWriteAsync(
            new ConditionalHolonWriteRequest(new ConditionalHolonWrite(Guid.NewGuid(), actor, type,
                new[] { new HolonWriteCondition(value.Id, expected) }), operation, new[] { value }, saveChildren: false));
        Succeeded(result, $"{operation} on {type}");
        return result.Result.Single();
    }

    private static Task<OASISResult<IEnumerable<IHolon>>> ApplyAsync(IOASISStorageProvider target, string sourceId, Guid actor,
        IHolon record, ConditionalHolonOperation operation = ConditionalHolonOperation.Save)
        => ((ICommittedHolonReplicaStorageProvider)target).ApplyCommittedHolonReplicaAsync(
            new CommittedHolonReplicaRequest(Guid.NewGuid(), sourceId, SourceType, actor, operation, new[] { record }, saveChildren: false));

    private static void Succeeded<T>(OASISResult<T> result, string what)
        => Require(result != null && !result.IsError, $"{what} failed: {result?.ErrorCode} {result?.Message} {result?.Exception}");

    private static void Refused(OASISResult<IEnumerable<IHolon>> result, string what)
        => Require(result.IsError && result.ErrorCode == Conflict, $"{what} was not refused: {result.ErrorCode} {result.Message}");

    private static void Require(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }
}
