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
/// Records that existed before replication was switched on reach a replica at a later version with no predecessor
/// there. Run against a real SQLite source and a real MongoDB, SQLite or Neo4j target.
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

            // Created and edited before the target ever saw it: the latest revision is copied whole.
            var first = await WriteAsync(source, SourceType, actor, New(), null);
            var second = await EditAsync(source, actor, first, "second");
            var copied = await ApplyAsync(target, sourceId, actor, second);
            Succeeded(copied, "a later version of a record the replica has never seen");
            Require(copied.Result.Single().VersionId == second.VersionId && copied.Result.Single().Version == 2, "the copy is the sent version");

            // From then on it follows the lineage, and an older revision is still a conflict.
            var third = await EditAsync(source, actor, second, "third");
            var fourth = await EditAsync(source, actor, third, "fourth");
            Refused(await ApplyAsync(target, sourceId, actor, fourth), "a skipped revision of a known record");
            Succeeded(await ApplyAsync(target, sourceId, actor, third), "the next revision");
            Succeeded(await ApplyAsync(target, sourceId, actor, fourth), "the revision after it");
            Refused(await ApplyAsync(target, sourceId, actor, first), "an older revision of a known record");

            // A delete of a never-seen record arrives as its tombstone.
            var doomed = await WriteAsync(source, SourceType, actor, New(), null);
            var tombstone = await WriteAsync(source, SourceType, actor, Copy(doomed), doomed, ConditionalHolonOperation.SoftDelete);
            var deleted = await ApplyAsync(target, sourceId, actor, tombstone, ConditionalHolonOperation.SoftDelete);
            Succeeded(deleted, "a delete of a record the replica has never seen");
            Require(deleted.Result.Single().IsDeleted, "the copy is deleted");

            // A hard delete of a never-seen record has nothing to remove and is reported.
            var gone = await WriteAsync(source, SourceType, actor, New(), null);
            var goneSoft = await WriteAsync(source, SourceType, actor, Copy(gone), gone, ConditionalHolonOperation.SoftDelete);
            var goneHard = await WriteAsync(source, SourceType, actor, Copy(goneSoft), goneSoft, ConditionalHolonOperation.HardDelete);
            Refused(await ApplyAsync(target, sourceId, actor, goneHard, ConditionalHolonOperation.HardDelete),
                "a hard delete of a record the replica has never seen");

            // The target's own live record with the same id is a real conflict.
            var local = New();
            await WriteAsync(target, targetType, actor, Copy(local), null);
            var mine = await EditAsync(source, actor, await WriteAsync(source, SourceType, actor, Copy(local), null), "source");
            Refused(await ApplyAsync(target, sourceId, actor, mine), "a record the target wrote itself");

            // So is one the target wrote and then removed: absence of the live record is not absence of lineage.
            var removed = New();
            var written = await WriteAsync(target, targetType, actor, Copy(removed), null);
            var softened = await WriteAsync(target, targetType, actor, Copy(written), written, ConditionalHolonOperation.SoftDelete);
            await WriteAsync(target, targetType, actor, Copy(softened), softened, ConditionalHolonOperation.HardDelete);
            var again = await EditAsync(source, actor, await WriteAsync(source, SourceType, actor, Copy(removed), null), "source");
            Refused(await ApplyAsync(target, sourceId, actor, again), "a record the target removed itself");

            // A record never written again has no obligation; the operator's backfill copies it, once.
            var idle = await WriteAsync(source, SourceType, actor, New(), null);
            Task<IReadOnlyList<Guid>> List(Guid after, int take, System.Threading.CancellationToken token)
                => Task.FromResult<IReadOnlyList<Guid>>(after == Guid.Empty ? new[] { idle.Id } : Array.Empty<Guid>());
            var options = new ReplicaBackfillOptions(actor, sourceId, SourceType, targetType, DateTime.UtcNow,
                Apply: false, Limit: 10, Pause: TimeSpan.Zero, After: Guid.Empty);
            var dry = await ReplicaBackfill.RunAsync(options, List, source, target);
            Require(dry.Missing == 1 && dry.Copied == 0, "a dry run only counts");
            var run = await ReplicaBackfill.RunAsync(options with { Apply = true }, List, source, target);
            Require(run.Copied == 1 && run.Failed.Count == 0 && run.Finished, "the backfill copies the record");
            var rerun = await ReplicaBackfill.RunAsync(options with { Apply = true }, List, source, target);
            Require(rerun.Present == 1 && rerun.Copied == 0, "a repeated run copies nothing");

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

    /// <summary>The engine's own outbox: a held record blocks its later writes and no other record.</summary>
    private static async Task HeldRecordStopsOnlyItsOwnWritesAsync(IOASISStorageProvider provider, ProviderType type, Guid actor)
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

        var held = await Replicated(New(), null);
        var other = await Replicated(New(), null);
        var later = Copy(held);
        later.Name = "later write of the held record";
        await Replicated(later, held);

        var outbox = ((IHolonReplicationOutboxSource)provider).GetHolonReplicationOutbox().Result;
        async Task<HolonDeliveryClaim> Claim()
        {
            var claimed = await outbox.ClaimNextAsync(targetId, "ordering-worker", TimeSpan.FromMinutes(1));
            Succeeded(claimed, "claim");
            return claimed.Result;
        }
        bool Names(HolonDeliveryClaim claim, IHolon record)
            => claim != null && HolonDeliveryOrdering.Records(claim.PayloadJson, targetId).Contains(record.Id);

        var first = await Claim();
        Require(Names(first, held), "the oldest obligation is claimed first");
        Succeeded(await outbox.FinishAsync(first, HolonDeliveryOutcome.ReconciliationRequired, "TEST_HELD", "held by the test"), "hold");
        var second = await Claim();
        Require(Names(second, other), "an unrelated record passes a held one");
        Require(await Claim() == null, "a later write of the held record waits");
        Succeeded(await outbox.FinishAsync(second, HolonDeliveryOutcome.Completed), "complete");
        Require(await Claim() == null, "the held record still blocks its own later write");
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
