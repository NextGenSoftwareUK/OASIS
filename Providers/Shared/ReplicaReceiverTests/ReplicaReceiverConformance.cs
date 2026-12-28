#nullable disable
using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.ReplicaReceiverTests;

/// <summary>
/// The replica receiver contract, run against a real, activated provider. Linked into each provider's integration
/// test project. It has no test framework dependency: every broken rule throws.
/// </summary>
public static class ReplicaReceiverConformance
{
    private const ProviderType Source = ProviderType.SQLLiteDBOASIS;
    private const string SourceId = "replica-receiver-conformance";

    /// <summary>A missing setting fails the test; it never skips it.</summary>
    public static string Setting(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"The {name} environment variable is required for the replica receiver tests.");
        return value;
    }

    public static async Task NewRecordIsCopied(IOASISStorageProvider provider)
    {
        var record = Record(Guid.NewGuid(), 1);
        Accepted(await Apply(provider, Save(record)), record);
        await Stored(provider, record);
    }

    public static async Task UnseenLaterVersionIsRefused(IOASISStorageProvider provider)
    {
        var id = Guid.NewGuid();
        foreach (var version in new[] { 2, 7 })
        {
            var later = Record(id, version);
            later.PreviousVersionId = Guid.NewGuid();
            Refused(await Apply(provider, Save(later)));
            await Absent(provider, id);
        }

        // Nothing was stored by the refusals, so the record's first revision is still accepted.
        var first = Record(id, 1);
        Accepted(await Apply(provider, Save(first)), first);
        await Stored(provider, first);
    }

    public static async Task RefusedRecordDoesNotBlockUnrelatedRecord(IOASISStorageProvider provider)
    {
        var refused = Record(Guid.NewGuid(), 2);
        refused.PreviousVersionId = Guid.NewGuid();
        Refused(await Apply(provider, Save(refused)));

        var unrelated = Record(Guid.NewGuid(), 1);
        Accepted(await Apply(provider, Save(unrelated)), unrelated);
        await Stored(provider, unrelated);
        await Absent(provider, refused.Id);
    }

    public static async Task HardDeleteOfUnseenRecordIsRefused(IOASISStorageProvider provider)
    {
        var actor = Guid.NewGuid();
        var tombstone = Record(Guid.NewGuid(), 2);
        tombstone.PreviousVersionId = Guid.NewGuid();
        tombstone.IsActive = false;
        tombstone.DeletedDate = DateTime.UtcNow;
        tombstone.DeletedByAvatarId = actor;
        Refused(await Apply(provider, new CommittedHolonReplicaRequest(Guid.NewGuid(), SourceId, Source, actor,
            ConditionalHolonOperation.HardDelete, new[] { tombstone }, saveChildren: false)));
        await Absent(provider, tombstone.Id);

        var first = Record(tombstone.Id, 1);
        Accepted(await Apply(provider, Save(first)), first);
    }

    public static async Task SameDeliveryTwiceChangesNothing(IOASISStorageProvider provider)
    {
        var record = Record(Guid.NewGuid(), 1);
        var delivery = Save(record);
        var first = Accepted(await Apply(provider, delivery), record);
        var before = await Stored(provider, record);
        var second = Accepted(await Apply(provider, delivery), record);
        var after = await Stored(provider, record);

        var authority = provider.ProviderType.Value;
        Equal(CosmicConcurrency.GetProviderRevisionId(first, authority), CosmicConcurrency.GetProviderRevisionId(second, authority),
            "the replayed acknowledgement's revision");
        Equal(CosmicConcurrency.GetProviderRevisionId(before, authority), CosmicConcurrency.GetProviderRevisionId(after, authority),
            "the stored revision after the replay");
        Equal(before.Version, after.Version, "the stored version after the replay");
        Equal(before.ModifiedDate, after.ModifiedDate, "the stored modified date after the replay");
    }

    private static Holon Record(Guid id, int version)
    {
        var record = new Holon { Id = id, Version = version, VersionId = Guid.NewGuid(), Name = $"replica {id:N} v{version}", IsActive = true };
        CosmicConcurrency.SetProviderRevisionId(record, Source, Guid.NewGuid());
        return record;
    }

    private static CommittedHolonReplicaRequest Save(Holon record)
        => new(Guid.NewGuid(), SourceId, Source, Guid.NewGuid(), ConditionalHolonOperation.Save, new[] { record }, saveChildren: false);

    private static Task<OASISResult<System.Collections.Generic.IEnumerable<IHolon>>> Apply(
        IOASISStorageProvider provider, CommittedHolonReplicaRequest request)
        => provider is ICommittedHolonReplicaStorageProvider receiver
            ? receiver.ApplyCommittedHolonReplicaAsync(request)
            : throw new InvalidOperationException($"{provider.GetType().Name} is not a replica receiver.");

    private static IHolon Accepted(OASISResult<System.Collections.Generic.IEnumerable<IHolon>> result, Holon source)
    {
        if (result == null || result.IsError || result.Result == null)
            throw new InvalidOperationException($"The delivery was not accepted: {result?.ErrorCode} {result?.Message} {result?.Exception}");
        var acknowledged = result.Result.Single();
        Equal(source.Id, acknowledged.Id, "the acknowledged id");
        Equal(source.VersionId, acknowledged.VersionId, "the acknowledged version id");
        return acknowledged;
    }

    private static void Refused(OASISResult<System.Collections.Generic.IEnumerable<IHolon>> result)
    {
        if (result == null || !result.IsError || result.ErrorCode != "COSMIC_REPLICA_LINEAGE_CONFLICT" || string.IsNullOrWhiteSpace(result.Message))
            throw new InvalidOperationException(
                $"Expected a reported COSMIC_REPLICA_LINEAGE_CONFLICT refusal, got: {result?.IsError} {result?.ErrorCode} {result?.Message} {result?.Exception}");
    }

    private static async Task<IHolon> Stored(IOASISStorageProvider provider, Holon source)
    {
        var loaded = await provider.LoadHolonAsync(source.Id, loadChildren: false);
        if (loaded.IsError || loaded.Result == null)
            throw new InvalidOperationException($"The replicated record could not be loaded: {loaded.ErrorCode} {loaded.Message} {loaded.Exception}");
        Equal(source.VersionId, loaded.Result.VersionId, "the stored version id");
        Equal(source.Version, loaded.Result.Version, "the stored version");
        Equal(source.Name, loaded.Result.Name, "the stored name");
        return loaded.Result;
    }

    // Callers also prove the read path and the empty store by then accepting or loading a record.
    private static async Task Absent(IOASISStorageProvider provider, Guid id)
    {
        var loaded = await provider.LoadHolonAsync(id, loadChildren: false);
        if (loaded.Result != null)
            throw new InvalidOperationException($"A refused delivery left record {id} behind.");
    }

    private static void Equal<T>(T expected, T actual, string what)
    {
        if (!Equals(expected, actual))
            throw new InvalidOperationException($"Expected {what} to be {expected}, got {actual}.");
    }
}
