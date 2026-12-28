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
/// Delivery refuses a later version of a record a replica has never seen; an explicit first copy enrols it. Run against a real SQLite source and a real MongoDB, SQLite or Neo4j target.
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

            // An explicit first copy enrols it, and it then carries on.
            Succeeded(await ((ICommittedHolonReplicaInitializationStorageProvider)target).InitializeCommittedHolonReplicaAsync(
                new CommittedHolonReplicaRequest(Guid.NewGuid(), sourceId, SourceType, actor, ConditionalHolonOperation.Save,
                    new[] { second }, saveChildren: false)), "a first copy of the refused record");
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

    /// <summary>A second delivery of the revision the receiver already holds is acknowledged and writes nothing.</summary>
    /// <param name="stored">Reads what the receiver has stored natively, as comparable text.</param>
    public static Task RepeatedHeldDeliveryAsync(IOASISStorageProvider target, ProviderType targetType, Func<Task<string>> stored)
        => WithHeldRecordAsync(target, async (sourceId, actor, record, held) =>
        {
            var before = await stored();
            var repeated = await ApplyAsync(target, sourceId, actor, Copy(record));
            Succeeded(repeated, "a repeated delivery of the held revision");
            var acknowledged = repeated.Result.Single();
            Require(acknowledged.VersionId == held.VersionId && CosmicConcurrency.GetProviderRevisionId(acknowledged, targetType)
                == CosmicConcurrency.GetProviderRevisionId(held, targetType), "the acknowledgement names another revision");
            Require(await stored() == before, "the repeated delivery wrote to the receiver");
        });

    /// <summary>The same version number under another VersionId is refused and writes nothing.</summary>
    public static Task HeldVersionUnderAnotherVersionIdIsRefusedAsync(IOASISStorageProvider target, Func<Task<string>> stored)
        => WithHeldRecordAsync(target, async (sourceId, actor, record, _) =>
        {
            var before = await stored();
            var other = Copy(record);
            other.VersionId = Guid.NewGuid();
            Refused(await ApplyAsync(target, sourceId, actor, other), "another VersionId at the held version");
            Require(await stored() == before, "the refused delivery wrote to the receiver");
        });

    /// <summary>The held VersionId and version with different content is refused and writes nothing.</summary>
    public static Task HeldVersionIdWithChangedNameIsRefusedAsync(IOASISStorageProvider target, Func<Task<string>> stored)
        => WithHeldRecordAsync(target, async (sourceId, actor, record, _) =>
        {
            var before = await stored();
            var changed = Copy(record);
            changed.Name = "changed name under the held VersionId";
            Refused(await ApplyAsync(target, sourceId, actor, changed), "a changed name under the held VersionId");
            Require(await stored() == before, "the refused delivery wrote to the receiver");
        });

    /// <summary>Delivers one new record from a real SQLite source, then runs the check against the receiver holding it.</summary>
    private static async Task WithHeldRecordAsync(IOASISStorageProvider target, Func<string, Guid, IHolon, IHolon, Task> check)
    {
        var folder = Directory.CreateTempSubdirectory("held-replica-");
        var source = new NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.SQLLiteDBOASIS(
            $"Data Source={Path.Combine(folder.FullName, "source.db")};Pooling=False");
        var sourceId = "held-replica-source-" + Guid.NewGuid().ToString("N");
        var actor = Guid.NewGuid();
        try
        {
            Succeeded(await source.ActivateProviderAsync(), "activate source");
            Succeeded(await target.ActivateProviderAsync(), "activate target");
            var record = await WriteAsync(source, SourceType, actor, New(), null);
            var first = await ApplyAsync(target, sourceId, actor, Copy(record));
            Succeeded(first, "the first delivery");
            await check(sourceId, actor, record, first.Result.Single());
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
