using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

/// <summary>
/// The committed-replica receiver, the conditional and replicating write with its durable outbox, and the caught-up mark,
/// over an <see cref="IHolonReplicaStateStore"/>. Records are read and written with the canonical record serializer, so
/// records a provider already holds are read as they are. Nothing kept here is ever trimmed.
/// </summary>
public sealed partial class HolonStateReplica
{
    private readonly IHolonReplicaStateStore _store;
    private readonly ProviderType _authority;

    public HolonStateReplica(IHolonReplicaStateStore store, ProviderType authority)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _authority = authority;
    }

    private sealed class LineageConflictException(string message) : InvalidOperationException(message);
    private sealed class BindingException(string code, string message) : InvalidOperationException(message)
    { public string Code { get; } = code; }

    /// <summary>The state and record changes of one operation, committed together.</summary>
    private sealed class Unit
    {
        private readonly IHolonReplicaStateSession _session;
        private readonly Dictionary<Guid, string> _records = new();
        public JObject State { get; }
        public bool Changed { get; set; }

        public Unit(IHolonReplicaStateSession session)
        {
            _session = session;
            var text = session.ReadState();
            if (text == null) { State = new JObject(); return; }
            using var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None };
            State = JObject.Load(reader);
        }

        public JObject Section(string name)
        {
            if (State[name] == null) State[name] = new JObject();
            return State[name] as JObject ?? throw new InvalidDataException("Invalid replica state field: " + name);
        }

        public Holon Read(Guid id)
        {
            var json = _records.TryGetValue(id, out var staged) ? staged : _session.ReadRecord(id);
            if (json == null) return null;
            var record = OasisJson.DeserializeStored<Holon>(json);
            return record != null && record.Id == id ? record
                : throw new InvalidDataException("A stored record differs from its identity.");
        }

        public IEnumerable<Guid> RecordIds() => _session.ReadRecordIds();

        public void Write(Guid id, Holon record)
        {
            _records[id] = record == null ? null : OasisJson.Serialize(record);
        }

        public void Commit()
        {
            if (Changed || _records.Count != 0) _session.Commit(Changed ? State.ToString(Formatting.None) : null, _records);
        }
    }

    private Task<T> RunAsync<T>(Func<Unit, T> work, CancellationToken token)
        => _store.ExecuteAsync(session =>
        {
            var unit = new Unit(session);
            var result = work(unit);
            token.ThrowIfCancellationRequested();
            unit.Commit();
            return result;
        }, token);

    private CosmicStorageIdentity Identity(Unit unit)
    {
        var stored = (string)unit.State["storeId"];
        if (stored == null)
        {
            unit.State["storeId"] = stored = Guid.NewGuid().ToString("D");
            unit.Changed = true;
        }
        var endpoint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(_authority + ":" + _store.Endpoint)));
        return new CosmicStorageIdentity(_authority, endpoint, Guid.ParseExact(stored, "D"));
    }

    private void RequireStorage(Unit unit, CosmicStorageIdentity expected, string code)
    {
        if (expected != null && Identity(unit).BindingFingerprint != expected.BindingFingerprint)
            throw new BindingException(code, "This store is not the enrolled native store.");
    }

    private static OASISResult<T> Failure<T>(string fallbackCode, Exception cause) => new()
    {
        IsError = true, ErrorCount = 1, Message = cause.Message, Exception = cause,
        ErrorCode = cause switch
        {
            HolonReplicaStoreBusyException => HolonReplicaStoreBusyException.Code,
            CosmicConcurrencyException => CosmicConcurrencyException.Code,
            LineageConflictException => "COSMIC_REPLICA_LINEAGE_CONFLICT",
            BindingException binding => binding.Code,
            _ => fallbackCode
        }
    };

    private async Task<OASISResult<T>> ResultAsync<T>(Func<Unit, T> work, string code, CancellationToken token)
    {
        try { return new OASISResult<T>(await RunAsync(work, token).ConfigureAwait(false)); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception cause) { return Failure<T>(code, cause); }
    }

    public Task<OASISResult<CosmicStorageIdentity>> CaptureStorageIdentityAsync(CancellationToken cancellationToken = default)
        => ResultAsync(Identity, "COSMIC_REPLICA_STORAGE_BINDING_INVALID", cancellationToken);

    private Guid RevisionOf(IHolon record) => CosmicConcurrency.GetProviderRevisionId(record, _authority) ?? Guid.Empty;

    // ---- Conditional and replicating writes ----

    public async Task<OASISResult<IEnumerable<IHolon>>> WriteAsync(ConditionalHolonWriteRequest request,
        HolonReplicationEnrollment enrollment, CancellationToken cancellationToken = default)
    {
        try
        {
            var plan = enrollment == null ? ConditionalHolonPlan.Create(request, _authority)
                : ConditionalHolonPlan.CreateReplicating(request, _authority, enrollment);
            if (enrollment != null && (enrollment.SourceStorageIdentity == null || enrollment.NativeRoutes.Count == 0))
                throw new ArgumentException("Replication requires a physical source and native target routes.");
            return await RunAsync(unit => Write(unit, plan, enrollment), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception cause) { return Failure<IEnumerable<IHolon>>("COSMIC_CONDITIONAL_WRITE_FAILED", cause); }
    }

    private OASISResult<IEnumerable<IHolon>> Write(Unit unit, ConditionalHolonPlan plan, HolonReplicationEnrollment enrollment)
    {
        RequireStorage(unit, enrollment?.SourceStorageIdentity, "COSMIC_SOURCE_STORAGE_BINDING_MISMATCH");
        var receipts = unit.Section("conditionalReceipts");
        var operationId = plan.OperationId.ToString("D");
        if (receipts[operationId] != null) return Acknowledge((string)receipts[operationId], plan);

        var previous = new Dictionary<Guid, Holon>();
        var conflicts = new List<CosmicConcurrencyConflict>();
        foreach (var node in plan.Nodes)
        {
            var id = node.Snapshot.Id;
            var current = unit.Read(id);
            previous.Add(id, current);
            var expected = plan.ExpectedRevisions[id];
            var actual = current == null ? (Guid?)null : RevisionOf(current);
            if (expected != actual)
                conflicts.Add(new CosmicConcurrencyConflict { HolonId = id, ExpectedRevisionId = expected,
                    ActualRevisionId = actual, ActualVersionId = current?.VersionId, ActualVersion = current?.Version });
        }
        if (conflicts.Count != 0) throw new CosmicConcurrencyException(conflicts);

        var saving = plan.Operation == ConditionalHolonOperation.Save;
        var now = DateTime.UtcNow;
        var snapshots = new Dictionary<Guid, Holon>();
        foreach (var node in plan.Nodes)
        {
            var prior = previous[node.Snapshot.Id];
            var record = saving ? node.Snapshot : OasisJson.Project<Holon>(prior);
            if (saving) HolonSaveLifecycle.RequireCompatibleSave(prior, record);
            record.ChildRoleManifestJson = HolonChildRolePersistence.Resolve(node,
                saving ? HolonChildRoleWriteKind.SourceSave : HolonChildRoleWriteKind.SourceDelete,
                prior != null, prior?.ChildRoleManifestJson);
            record.Version = 0;
            record.VersionId = Guid.Empty;
            record.PreviousVersionId = Guid.Empty;
            // Completes synchronously: nothing is archived.
            StoredRecordVersions.StampAsync(record.Id, record, prior, null).GetAwaiter().GetResult();
            record.CreatedDate = prior?.CreatedDate ?? now;
            record.CreatedByAvatarId = prior?.CreatedByAvatarId ?? plan.ActorId;
            record.CreatedProviderType = prior?.CreatedProviderType ?? new NextGenSoftware.Utilities.EnumValue<ProviderType>(_authority);
            record.ModifiedDate = prior == null ? DateTime.MinValue : now;
            record.ModifiedByAvatarId = prior == null ? Guid.Empty : plan.ActorId;
            record.InstanceSavedOnProviderType = new NextGenSoftware.Utilities.EnumValue<ProviderType>(_authority);
            record.IsNewHolon = false;
            if (!saving)
            {
                record.IsActive = false;
                record.DeletedDate = now;
                record.DeletedByAvatarId = plan.ActorId;
            }
            record.ProviderUniqueStorageKey ??= new Dictionary<ProviderType, string>();
            record.ProviderUniqueStorageKey[_authority] = record.Id.ToString();
            CosmicConcurrency.SetProviderRevisionId(record, _authority, Guid.NewGuid());
            snapshots.Add(record.Id, record);
        }
        // Records are written before navigation is attached: relationships are held by id.
        foreach (var record in snapshots.Values)
        {
            if (plan.Operation == ConditionalHolonOperation.HardDelete) Remember(unit, record);
            else unit.Write(record.Id, record);
        }
        foreach (var record in snapshots.Values)
            record.Children = plan.ChildIds[record.Id].Select(id => (IHolon)snapshots[id]).ToList();
        var roots = plan.RootIds.Select(id => (IHolon)snapshots[id]).ToArray();
        var delta = HolonCommittedDelta.Capture(plan.OperationId, plan.ActorId, plan.Authority, plan.Operation,
            now, previous.Values.Where(record => record != null), snapshots.Values, retainStoredValues: false);
        var acknowledgement = ConditionalHolonReceipt.Write(roots, plan, delta);
        var acknowledged = Acknowledge(acknowledgement, plan);
        receipts[operationId] = acknowledgement;
        unit.Changed = true;
        if (enrollment != null) Enqueue(unit, plan, acknowledged.Result, now);
        return acknowledged;
    }

    private static OASISResult<IEnumerable<IHolon>> Acknowledge(string receipt, ConditionalHolonPlan plan)
    {
        var roots = ConditionalHolonReceipt.Read(receipt, plan, out var delta);
        var result = ConditionalHolonAcknowledgement.Create(roots, plan.Operation);
        result.MetaData ??= new Dictionary<string, string>();
        result.MetaData["COSMIC.OperationId"] = plan.OperationId.ToString("D");
        if (delta != null) result.MetaData[HolonCommittedDelta.ResultMetadataKey] = delta.SummaryJson;
        return result;
    }

    /// <summary>A removed record leaves its last version behind, so an older copy of it is never taken back.</summary>
    private static void Remember(Unit unit, Holon removed)
    {
        unit.Section("deleted")[removed.Id.ToString("D")] = new JObject
        { ["version"] = removed.Version, ["versionId"] = removed.VersionId.ToString("D") };
        unit.Changed = true;
        unit.Write(removed.Id, null);
    }

    // ---- Committed-replica receiver ----

    public async Task<OASISResult<IEnumerable<IHolon>>> ApplyAsync(CommittedHolonReplicaRequest request,
        CosmicStorageIdentity expectedStorage, CancellationToken cancellationToken = default)
    {
        try
        {
            CommittedHolonReplicaPlan.ValidateNativeDestination(request, expectedStorage);
            var plan = CommittedHolonReplicaPlan.Create(request, _authority);
            var roots = await RunAsync(unit => Apply(unit, plan, expectedStorage), cancellationToken).ConfigureAwait(false);
            return Applied(roots, plan);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception cause) { return Failure<IEnumerable<IHolon>>("COSMIC_REPLICA_WRITE_FAILED", cause); }
    }

    private static OASISResult<IEnumerable<IHolon>> Applied(IEnumerable<IHolon> roots, CommittedHolonReplicaPlan plan)
        => new(roots)
        {
            IsSaved = plan.Operation == ConditionalHolonOperation.Save,
            SavedCount = plan.Operation == ConditionalHolonOperation.Save ? plan.Nodes.Count : 0,
            IsDeleted = plan.Operation != ConditionalHolonOperation.Save
        };

    private IEnumerable<IHolon> Apply(Unit unit, CommittedHolonReplicaPlan plan, CosmicStorageIdentity expectedStorage)
    {
        RequireStorage(unit, expectedStorage, "COSMIC_REPLICA_STORAGE_BINDING_MISMATCH");
        var receipts = unit.Section("replicaReceipts");
        var operationId = plan.OperationId.ToString("D");
        if (receipts[operationId] != null)
            return ConditionalHolonReceipt.Read((string)receipts[operationId], plan);

        var heads = unit.Section("replicaHeads");
        var held = new Dictionary<Guid, IHolon>();
        var conflicts = new List<Guid>();
        foreach (var node in plan.Nodes)
        {
            var incoming = node.Snapshot;
            var current = unit.Read(incoming.Id);
            var head = heads[incoming.Id.ToString("D")];
            var basedOnCurrent = current != null && current.VersionId == incoming.PreviousVersionId
                && incoming.Version - 1 == current.Version;
            if (head == null)
            {
                var removed = unit.Section("deleted")[incoming.Id.ToString("D")];
                var follows = current != null ? basedOnCurrent
                    : removed != null ? incoming.Version - 1 == (int)removed["version"]
                        && incoming.PreviousVersionId.ToString("D") == (string)removed["versionId"]
                    : incoming.Version == 1 && incoming.PreviousVersionId == Guid.Empty;
                if (!follows) conflicts.Add(incoming.Id);
                continue;
            }
            var stored = HolonReplicaHeadRecord.Read(incoming.Id, _authority, (string)head["source"],
                (string)head["authority"], (string)head["snapshot"], (string)head["digest"], (string)head["revision"],
                (bool)head["hardDeleted"]);
            var evidence = stored.Evidence;
            var fromSource = evidence.SourceId == plan.SourceId && evidence.SourceAuthority == plan.SourceAuthority;
            if (plan.Operation != ConditionalHolonOperation.HardDelete && !evidence.HardDeleted && fromSource
                && current != null && current.VersionId == incoming.VersionId && current.Version == incoming.Version
                && evidence.VersionId == incoming.VersionId && RevisionOf(current) == evidence.ProviderRevisionId)
                held.Add(incoming.Id, stored.Snapshot);
            // A change based on the record as it is here now is taken, unless the same version was rewritten
            // here without a new version.
            if (basedOnCurrent && !(current.VersionId == evidence.VersionId && RevisionOf(current) != evidence.ProviderRevisionId))
                continue;
            var matchesHead = evidence.HardDeleted ? current == null
                : current != null && current.VersionId == evidence.VersionId && current.Version == evidence.Version
                    && RevisionOf(current) == evidence.ProviderRevisionId;
            if (!fromSource || incoming.PreviousVersionId != evidence.VersionId || incoming.Version - 1 != evidence.Version
                || !matchesHead)
                conflicts.Add(incoming.Id);
        }
        if (held.Count == plan.Nodes.Count && plan.AcknowledgeHeld(held) is { } already) return already;
        if (conflicts.Count != 0)
            throw new LineageConflictException("The replica does not continue the enrolled source's lineage for: "
                + string.Join(", ", conflicts.Take(16)));
        return Store(unit, plan, operationId);
    }

    private IEnumerable<IHolon> Store(Unit unit, CommittedHolonReplicaPlan plan, string operationId)
    {
        var heads = unit.Section("replicaHeads");
        var hardDeleted = plan.Operation == ConditionalHolonOperation.HardDelete;
        var snapshots = plan.Nodes.ToDictionary(node => node.Snapshot.Id, node => node.Snapshot);
        foreach (var record in snapshots.Values)
        {
            record.ProviderUniqueStorageKey ??= new Dictionary<ProviderType, string>();
            record.ProviderUniqueStorageKey[_authority] = record.Id.ToString();
            record.PreviousVersionProviderUniqueStorageKey ??= new Dictionary<ProviderType, string>();
            record.PreviousVersionProviderUniqueStorageKey.Remove(_authority);
            record.ProviderMetaData?.Remove(_authority);
            var revision = Guid.NewGuid();
            CosmicConcurrency.SetProviderRevisionId(record, _authority, revision);
            record.InstanceSavedOnProviderType = new NextGenSoftware.Utilities.EnumValue<ProviderType>(_authority);
            plan.ValidateAcknowledgedRecord(record);
            var snapshot = StoredRecordJson.Serialize<IHolon>(record);
            if (hardDeleted) Remember(unit, record);
            else
            {
                if (unit.Section("deleted").Remove(record.Id.ToString("D"))) unit.Changed = true;
                unit.Write(record.Id, record);
            }
            heads[record.Id.ToString("D")] = new JObject
            {
                ["source"] = plan.SourceId,
                ["authority"] = plan.SourceAuthority.ToString(),
                ["snapshot"] = snapshot,
                ["digest"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(snapshot))),
                ["revision"] = revision.ToString("D"),
                ["hardDeleted"] = hardDeleted
            };
        }
        foreach (var record in snapshots.Values)
            record.Children = plan.ChildIds[record.Id].Select(id => (IHolon)snapshots[id]).ToList();
        var acknowledgement = ConditionalHolonReceipt.Write(plan.RootIds.Select(id => (IHolon)snapshots[id]).ToArray(), plan);
        unit.Section("replicaReceipts")[operationId] = acknowledgement;
        unit.Changed = true;
        return ConditionalHolonReceipt.Read(acknowledgement, plan);
    }

    // ---- Writes that queue nothing ----

    /// <summary>Saves records exactly as given, under the same lock and atomic commit as every other write.</summary>
    public Task SaveUnqueuedAsync(IReadOnlyList<Holon> records, CancellationToken cancellationToken = default)
        => RunAsync(unit =>
        {
            foreach (var record in records)
            {
                if (unit.Section("deleted").Remove(record.Id.ToString("D"))) unit.Changed = true;
                unit.Write(record.Id, record);
            }
            return true;
        }, cancellationToken);

    /// <summary>Removes a record and remembers that it was removed. False when there is no such record.</summary>
    public Task<bool> DeleteUnqueuedAsync(Guid id, CancellationToken cancellationToken = default)
        => RunAsync(unit =>
        {
            var current = unit.Read(id);
            if (current != null) Remember(unit, current);
            return current != null;
        }, cancellationToken);
}
