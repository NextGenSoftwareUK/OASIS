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
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

/// <summary>Frozen, owner-scoped provider-to-provider migration intent (X09).
/// The record set is explicit and ordered; there is no implicit whole-store scan.
/// The fingerprint binds every resumed run and every checkpoint to this exact intent.</summary>
public sealed class CosmicHolonMigrationPlan
{
    public const int MaximumRecords = 4096;
    public const int MaximumBatchSize = 256;
    public Guid MigrationId { get; }
    public Guid OwnerId { get; }
    public string SourceId { get; }
    public ProviderType SourceAuthority { get; }
    public ProviderType TargetAuthority { get; }
    public int BatchSize { get; }
    public IReadOnlyList<Guid> HolonIds { get; }
    public string CanonicalJson { get; }
    public string Fingerprint { get; }

    public CosmicHolonMigrationPlan(Guid migrationId, Guid ownerId, string sourceId, ProviderType sourceAuthority,
        ProviderType targetAuthority, IEnumerable<Guid> holonIds, int batchSize)
    {
        if (migrationId == Guid.Empty || ownerId == Guid.Empty)
            throw new ArgumentException("An exact migration identity and record owner are required.");
        if (string.IsNullOrWhiteSpace(sourceId) || sourceId.Length > 256 || sourceId != sourceId.Trim())
            throw new ArgumentException("A stable nonblank source identity of at most 256 characters is required.", nameof(sourceId));
        CosmicConcurrency.ValidateAuthority(sourceAuthority);
        CosmicConcurrency.ValidateAuthority(targetAuthority);
        if (sourceAuthority == targetAuthority)
            throw new ArgumentException("A migration moves records between different native stores.");
        if (batchSize < 1 || batchSize > MaximumBatchSize)
            throw new ArgumentOutOfRangeException(nameof(batchSize), "Select a batch of 1-256 records.");
        var ids = holonIds?.Take(MaximumRecords + 1).ToArray() ?? throw new ArgumentNullException(nameof(holonIds));
        if (ids.Length == 0 || ids.Length > MaximumRecords || ids.Any(id => id == Guid.Empty) || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("Select 1-4096 exact distinct record identities.", nameof(holonIds));
        MigrationId = migrationId; OwnerId = ownerId; SourceId = sourceId; SourceAuthority = sourceAuthority;
        TargetAuthority = targetAuthority; BatchSize = batchSize; HolonIds = Array.AsReadOnly(ids);
        CanonicalJson = new JObject
        {
            ["format"] = "cosmic-verified-holon-migration-v1", ["migrationId"] = migrationId.ToString("D"),
            ["ownerId"] = ownerId.ToString("D"), ["sourceId"] = sourceId, ["sourceAuthority"] = sourceAuthority.ToString(),
            ["targetAuthority"] = targetAuthority.ToString(), ["batchSize"] = batchSize,
            ["holonIds"] = new JArray(ids.Select(id => id.ToString("D")))
        }.ToString(Formatting.None);
        Fingerprint = CosmicHolonMigrationDigest.Of(CanonicalJson);
    }

    public int BatchCount => (HolonIds.Count + BatchSize - 1) / BatchSize;
    public IReadOnlyList<Guid> Batch(int index) => HolonIds.Skip(index * BatchSize).Take(BatchSize).ToArray();

    /// <summary>Deterministic per-record initialization operation. A resumed run reuses it,
    /// so the target receipt, not the checkpoint, decides whether a record was already written.</summary>
    public Guid OperationFor(Guid holonId)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes("cosmic-migration-operation-v1:" + Fingerprint + ":" + holonId.ToString("D")));
        var value = new byte[16]; Array.Copy(bytes, value, 16);
        value[7] = (byte)((value[7] & 0x0F) | 0x50); value[8] = (byte)((value[8] & 0x3F) | 0x80);
        return new Guid(value);
    }
}

internal static class CosmicHolonMigrationDigest
{
    internal static string Of(string text) => Convert.ToHexString(SHA256.HashData(new UTF8Encoding(false, true).GetBytes(text)));
}

public enum CosmicHolonMigrationRecordOutcome { Migrated, RecoveredFromReceipt }

/// <summary>Verified per-record result retained in the checkpoint.</summary>
public sealed class CosmicHolonMigrationRecord
{
    public Guid HolonId { get; set; }
    public Guid OperationId { get; set; }
    public CosmicHolonMigrationRecordOutcome Outcome { get; set; }
    public string SourceDigest { get; set; }
    public string TargetDigest { get; set; }
    public string ReceiptDigest { get; set; }
    public int Version { get; set; }
    public Guid VersionId { get; set; }
}

/// <summary>Durable batch checkpoint. Only fully verified batches are recorded; the
/// checksum detects edits, and the plan fingerprint refuses reuse for another intent.</summary>
public sealed class CosmicHolonMigrationCheckpoint
{
    public string Format { get; set; } = "cosmic-verified-holon-migration-checkpoint-v1";
    public Guid MigrationId { get; set; }
    public string PlanFingerprint { get; set; }
    public int CompletedBatches { get; set; }
    public int Attempts { get; set; }
    public List<CosmicHolonMigrationRecord> Records { get; set; } = new();
    public string Checksum { get; set; }

    internal string ComputeChecksum()
    {
        var copy = JObject.FromObject(this, JsonSerializer.Create(CosmicHolonMigrationJson.Settings));
        copy.Remove(nameof(Checksum));
        return CosmicHolonMigrationDigest.Of(copy.ToString(Formatting.None));
    }
}

internal static class CosmicHolonMigrationJson
{
    internal static readonly JsonSerializerSettings Settings = new()
    {
        Converters = { new Newtonsoft.Json.Converters.StringEnumConverter() },
        DateParseHandling = DateParseHandling.None, MissingMemberHandling = MissingMemberHandling.Error
    };
}

public interface ICosmicHolonMigrationCheckpointStore
{
    /// <summary>Returns a null result (not an error) when no checkpoint exists yet.</summary>
    Task<OASISResult<CosmicHolonMigrationCheckpoint>> ReadAsync(CosmicHolonMigrationPlan plan, CancellationToken cancellationToken = default);
    Task<OASISResult<bool>> WriteAsync(CosmicHolonMigrationPlan plan, CosmicHolonMigrationCheckpoint checkpoint, CancellationToken cancellationToken = default);
}

/// <summary>Host-owned folder; one flushed file per migration, replaced by same-directory atomic rename.</summary>
public sealed class FileCosmicHolonMigrationCheckpointStore : ICosmicHolonMigrationCheckpointStore
{
    private const int MaximumBytes = 8 * 1024 * 1024;
    private readonly string folder;
    public FileCosmicHolonMigrationCheckpointStore(string persistentFolder)
    {
        if (string.IsNullOrWhiteSpace(persistentFolder)) throw new ArgumentException("An explicit host-owned persistent folder is required.");
        folder = Path.GetFullPath(persistentFolder);
    }
    public string PathFor(Guid migrationId) => Path.Combine(folder, migrationId.ToString("D") + ".migration-checkpoint.json");

    public async Task<OASISResult<CosmicHolonMigrationCheckpoint>> ReadAsync(CosmicHolonMigrationPlan plan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        try
        {
            var path = PathFor(plan.MigrationId);
            if (!File.Exists(path)) return new OASISResult<CosmicHolonMigrationCheckpoint>(null) { IsLoaded = false };
            var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            if (bytes.Length == 0 || bytes.Length > MaximumBytes) throw new InvalidDataException("Checkpoint length is invalid.");
            var checkpoint = JsonConvert.DeserializeObject<CosmicHolonMigrationCheckpoint>(
                new UTF8Encoding(false, true).GetString(bytes), CosmicHolonMigrationJson.Settings);
            if (checkpoint == null || checkpoint.Checksum != checkpoint.ComputeChecksum())
                throw new InvalidDataException("Checkpoint checksum is invalid.");
            return new OASISResult<CosmicHolonMigrationCheckpoint>(checkpoint) { IsLoaded = true };
        }
        catch (Exception error)
        {
            return new OASISResult<CosmicHolonMigrationCheckpoint> { IsError = true, ErrorCount = 1, Exception = error,
                ErrorCode = "COSMIC_MIGRATION_CHECKPOINT_UNVERIFIED", Message = "The durable migration checkpoint could not be verified; it was not replaced." };
        }
    }

    public async Task<OASISResult<bool>> WriteAsync(CosmicHolonMigrationPlan plan, CosmicHolonMigrationCheckpoint checkpoint, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan); ArgumentNullException.ThrowIfNull(checkpoint);
        try
        {
            Directory.CreateDirectory(folder);
            var path = PathFor(plan.MigrationId);
            checkpoint.Checksum = checkpoint.ComputeChecksum();
            var bytes = new UTF8Encoding(false, true).GetBytes(JsonConvert.SerializeObject(checkpoint, Formatting.None, CosmicHolonMigrationJson.Settings));
            using (var pending = new FileStream(path + ".pending", FileMode.Create, FileAccess.Write, FileShare.None,
                4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await pending.WriteAsync(bytes, cancellationToken).ConfigureAwait(false); pending.Flush(true);
            }
            File.Move(path + ".pending", path, true);
            return new OASISResult<bool>(true) { IsSaved = true };
        }
        catch (Exception error)
        {
            return new OASISResult<bool> { IsError = true, ErrorCount = 1, Exception = error,
                ErrorCode = "COSMIC_MIGRATION_CHECKPOINT_WRITE_UNVERIFIED", Message = "The migration checkpoint write is unverified; resume will re-verify from target receipts." };
        }
    }
}

/// <summary>Host policy deciding whether an authenticated actor may migrate an owner's record.
/// The default admits only the record owner. It never grants decryption.</summary>
public interface ICosmicHolonMigrationAuthorizer
{
    Task<OASISResult<bool>> AuthorizeAsync(CosmicHolonMigrationPlan plan, Guid actorId, IHolon sourceRecord, CancellationToken cancellationToken);
}

public sealed class OwnerOnlyCosmicHolonMigrationAuthorizer : ICosmicHolonMigrationAuthorizer
{
    public static readonly OwnerOnlyCosmicHolonMigrationAuthorizer Instance = new();
    public Task<OASISResult<bool>> AuthorizeAsync(CosmicHolonMigrationPlan plan, Guid actorId, IHolon sourceRecord, CancellationToken cancellationToken)
        => Task.FromResult(new OASISResult<bool>(actorId != Guid.Empty && actorId == plan.OwnerId && sourceRecord.CreatedByAvatarId == plan.OwnerId));
}

/// <summary>Observation points for hosts and fault injection; they cannot change data.</summary>
public enum CosmicHolonMigrationStep { RecordCommittedBeforeCheckpoint, BatchCheckpointed }

public sealed class CosmicHolonMigrationRecordReconciliation
{
    public Guid HolonId { get; init; }
    public bool PresentAtSource { get; init; }
    public bool PresentAtTarget { get; init; }
    public string SourceDigest { get; init; }
    public string TargetDigest { get; init; }
    public bool DigestEqual { get; init; }
    public bool RevisionEqual { get; init; }
    public bool ParentEqual { get; init; }
    public bool ChildMembershipEqual { get; init; }
    public bool PermissionsEqual { get; init; }
    public bool ReceiptCommitted { get; init; }
    public bool CheckpointDigestEqual { get; init; }
    public bool Equivalent => PresentAtSource && PresentAtTarget && DigestEqual && RevisionEqual && ParentEqual
        && ChildMembershipEqual && PermissionsEqual && ReceiptCommitted && CheckpointDigestEqual;
}

/// <summary>Final reconciliation. Equivalence requires every planned record, no gaps and no mismatches.</summary>
public sealed class CosmicHolonMigrationReport
{
    public Guid MigrationId { get; init; }
    public string PlanFingerprint { get; init; }
    public ProviderType SourceAuthority { get; init; }
    public ProviderType TargetAuthority { get; init; }
    public int Planned { get; init; }
    public int CheckpointedRecords { get; init; }
    public int CompletedBatches { get; init; }
    public int Attempts { get; init; }
    public int InitializationsThisRun { get; init; }
    public int RecoveredFromReceiptsThisRun { get; init; }
    public IReadOnlyList<CosmicHolonMigrationRecordReconciliation> Records { get; init; }
    public IReadOnlyList<Guid> Missing => Records.Where(record => !record.PresentAtTarget).Select(record => record.HolonId).ToArray();
    public IReadOnlyList<Guid> Mismatched => Records.Where(record => record.PresentAtTarget && !record.Equivalent).Select(record => record.HolonId).ToArray();
    public IReadOnlyList<Guid> DuplicateCheckpointEntries { get; init; }
    public bool SourceRetained { get; init; } = true;
    public bool IsEquivalent => Records.Count == Planned && Records.All(record => record.Equivalent)
        && DuplicateCheckpointEntries.Count == 0 && CheckpointedRecords == Planned;
    public string Digest => CosmicHolonMigrationDigest.Of(JsonConvert.SerializeObject(new
    {
        MigrationId, PlanFingerprint, SourceAuthority = SourceAuthority.ToString(), TargetAuthority = TargetAuthority.ToString(), Planned,
        Records = Records.Select(record => new { record.HolonId, record.SourceDigest, record.TargetDigest, record.Equivalent })
    }, Formatting.None));
}

/// <summary>Resumable owner-scoped native-to-native holon migration with verified equivalence.
/// Each record is installed through the target's receipt-bound trusted baseline initialization,
/// which never replaces independent target data and replays exactly by operation identity.
/// Stored values (including authenticated metadata envelopes) are copied as ciphertext; the job
/// never holds a decryption key. The source is read only; cutover is a separate explicit step.</summary>
public sealed class CosmicHolonMigrationJob
{
    private readonly CosmicHolonMigrationPlan plan;
    private readonly IOASISStorageProvider source;
    private readonly IOASISStorageProvider target;
    private readonly ICosmicHolonMigrationCheckpointStore checkpoints;
    private readonly ICosmicHolonMigrationAuthorizer authorizer;
    public Func<CosmicHolonMigrationStep, Guid, Task> Observer { get; set; }

    public CosmicHolonMigrationJob(CosmicHolonMigrationPlan plan, IOASISStorageProvider source, IOASISStorageProvider target,
        ICosmicHolonMigrationCheckpointStore checkpoints, ICosmicHolonMigrationAuthorizer authorizer = null)
    {
        this.plan = plan ?? throw new ArgumentNullException(nameof(plan));
        this.source = source ?? throw new ArgumentNullException(nameof(source));
        this.target = target ?? throw new ArgumentNullException(nameof(target));
        this.checkpoints = checkpoints ?? throw new ArgumentNullException(nameof(checkpoints));
        this.authorizer = authorizer ?? OwnerOnlyCosmicHolonMigrationAuthorizer.Instance;
    }

    private static OASISResult<T> Fail<T>(string code, string message, Exception error = null)
        => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = error };

    // The receipt is bound to the record owner, not to whichever authorized actor ran a given attempt.
    internal static CommittedHolonReplicaRequest RequestFor(CosmicHolonMigrationPlan plan, IHolon record)
        => new(plan.OperationFor(record.Id), plan.SourceId, plan.SourceAuthority, plan.OwnerId, ConditionalHolonOperation.Save,
            new[] { record }, saveChildren: false, recursive: false);

    public static string RecordDigest(IHolon record, ProviderType comparisonTarget)
        => CommittedHolonReplicaPlan.PortableContentDigest(record, comparisonTarget);

    public async Task<OASISResult<CosmicHolonMigrationReport>> RunAsync(Guid actorId, CancellationToken cancellationToken = default)
    {
        if (target is not ICommittedHolonReplicaInitializationRecoveryStorageProvider receiver)
            return Fail<CosmicHolonMigrationReport>("COSMIC_MIGRATION_TARGET_UNSUPPORTED",
                "The target does not declare receipt-bound replica initialization and recovery.");
        if (source.ProviderType?.Value != plan.SourceAuthority || target.ProviderType?.Value != plan.TargetAuthority)
            return Fail<CosmicHolonMigrationReport>("COSMIC_MIGRATION_BINDING_INVALID", "The providers do not match the planned authorities.");

        // 1. Durable checkpoint, bound to this exact plan.
        var read = await checkpoints.ReadAsync(plan, cancellationToken).ConfigureAwait(false);
        if (read.IsError) return Fail<CosmicHolonMigrationReport>(read.ErrorCode, read.Message, read.Exception);
        var checkpoint = read.Result ?? new CosmicHolonMigrationCheckpoint { MigrationId = plan.MigrationId, PlanFingerprint = plan.Fingerprint };
        if (checkpoint.MigrationId != plan.MigrationId || checkpoint.PlanFingerprint != plan.Fingerprint
            || checkpoint.CompletedBatches < 0 || checkpoint.CompletedBatches > plan.BatchCount
            || checkpoint.Records.Count != plan.HolonIds.Take(checkpoint.CompletedBatches * plan.BatchSize).Count()
            || !checkpoint.Records.Select(record => record.HolonId).SequenceEqual(plan.HolonIds.Take(checkpoint.Records.Count)))
            return Fail<CosmicHolonMigrationReport>("COSMIC_MIGRATION_CHECKPOINT_CONFLICT",
                "The durable checkpoint belongs to another plan or does not cover an exact prefix of whole batches.");

        // 2. Authorization preflight over every planned record before any target write.
        var records = new Dictionary<Guid, IHolon>();
        foreach (var id in plan.HolonIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var loaded = await source.LoadHolonAsync(id, loadChildren: false).ConfigureAwait(false);
            if (loaded.IsError || loaded.Result == null || loaded.Result.Id != id)
                return Fail<CosmicHolonMigrationReport>("COSMIC_MIGRATION_SOURCE_MISSING", "A planned source record is not readable.", loaded.Exception);
            var allowed = await authorizer.AuthorizeAsync(plan, actorId, loaded.Result, cancellationToken).ConfigureAwait(false);
            if (allowed.IsError || !allowed.Result)
                return Fail<CosmicHolonMigrationReport>("COSMIC_MIGRATION_DENIED",
                    "The actor is not authorized to migrate every planned record; nothing was written.");
            records.Add(id, loaded.Result);
        }

        checkpoint.Attempts++;
        var written = await checkpoints.WriteAsync(plan, checkpoint, cancellationToken).ConfigureAwait(false);
        if (written.IsError) return Fail<CosmicHolonMigrationReport>(written.ErrorCode, written.Message, written.Exception);

        // 3. Batches after the checkpoint. A record committed before an interruption is
        //    recovered from its exact target receipt and never initialized twice.
        int initialized = 0, recovered = 0;
        for (var batch = checkpoint.CompletedBatches; batch < plan.BatchCount; batch++)
        {
            var verified = new List<CosmicHolonMigrationRecord>();
            foreach (var id in plan.Batch(batch))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var record = records[id];
                var request = RequestFor(plan, record);
                var sourceDigest = RecordDigest(record, plan.TargetAuthority);
                var prior = await receiver.ReadReplicaInitializationOutcomeAsync(request, cancellationToken).ConfigureAwait(false);
                if (prior.IsError) return Fail<CosmicHolonMigrationReport>("COSMIC_MIGRATION_RECEIPT_UNVERIFIED", prior.Message, prior.Exception);
                var outcome = CosmicHolonMigrationRecordOutcome.RecoveredFromReceipt;
                if (prior.Result.ReceiptState == ConditionalHolonReceiptState.Absent)
                {
                    var applied = await receiver.InitializeCommittedHolonReplicaAsync(request, cancellationToken).ConfigureAwait(false);
                    if (applied.IsError)
                        return Fail<CosmicHolonMigrationReport>(applied.ErrorCode ?? "COSMIC_MIGRATION_TARGET_REFUSED",
                            "The target refused the record; independent target data is never replaced. " + applied.Message, applied.Exception);
                    initialized++; outcome = CosmicHolonMigrationRecordOutcome.Migrated;
                    if (Observer != null) await Observer(CosmicHolonMigrationStep.RecordCommittedBeforeCheckpoint, id).ConfigureAwait(false);
                }
                else if (prior.Result.ReceiptState == ConditionalHolonReceiptState.Committed) recovered++;
                else return Fail<CosmicHolonMigrationReport>("COSMIC_MIGRATION_RECEIPT_UNVERIFIED", "The target receipt state is not decisive.");

                var receipt = await receiver.ReadReplicaInitializationOutcomeAsync(request, cancellationToken).ConfigureAwait(false);
                if (receipt.IsError || receipt.Result.ReceiptState != ConditionalHolonReceiptState.Committed)
                    return Fail<CosmicHolonMigrationReport>("COSMIC_MIGRATION_RECEIPT_UNVERIFIED", "The target has no committed receipt for the record.");
                var observed = await target.LoadHolonAsync(id, loadChildren: false).ConfigureAwait(false);
                if (observed.IsError || observed.Result == null)
                    return Fail<CosmicHolonMigrationReport>("COSMIC_MIGRATION_EQUIVALENCE_FAILED", "The migrated record is not readable at the target.");
                var targetDigest = RecordDigest(observed.Result, plan.TargetAuthority);
                if (targetDigest != sourceDigest || observed.Result.Version != record.Version || observed.Result.VersionId != record.VersionId)
                    return Fail<CosmicHolonMigrationReport>("COSMIC_MIGRATION_EQUIVALENCE_FAILED",
                        "The target record is not equal to the committed source record.");
                verified.Add(new CosmicHolonMigrationRecord
                {
                    HolonId = id, OperationId = request.OperationId, Outcome = outcome, SourceDigest = sourceDigest,
                    TargetDigest = targetDigest, ReceiptDigest = receipt.Result.ReceiptDigest, Version = record.Version, VersionId = record.VersionId
                });
            }
            checkpoint.Records.AddRange(verified);
            checkpoint.CompletedBatches = batch + 1;
            written = await checkpoints.WriteAsync(plan, checkpoint, cancellationToken).ConfigureAwait(false);
            if (written.IsError) return Fail<CosmicHolonMigrationReport>(written.ErrorCode, written.Message, written.Exception);
            if (Observer != null) await Observer(CosmicHolonMigrationStep.BatchCheckpointed, Guid.Empty).ConfigureAwait(false);
        }

        return await ReconcileAsync(plan, source, target, checkpointStore: checkpoints, initialized, recovered, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Read-only final reconciliation over both stores and the checkpoint.</summary>
    public static async Task<OASISResult<CosmicHolonMigrationReport>> ReconcileAsync(CosmicHolonMigrationPlan plan,
        IOASISStorageProvider source, IOASISStorageProvider target, ICosmicHolonMigrationCheckpointStore checkpointStore,
        int initializationsThisRun = 0, int recoveredThisRun = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (target is not ICommittedHolonReplicaInitializationRecoveryStorageProvider receiver)
            return Fail<CosmicHolonMigrationReport>("COSMIC_MIGRATION_TARGET_UNSUPPORTED", "The target cannot report initialization receipts.");
        var read = await checkpointStore.ReadAsync(plan, cancellationToken).ConfigureAwait(false);
        if (read.IsError) return Fail<CosmicHolonMigrationReport>(read.ErrorCode, read.Message, read.Exception);
        var checkpoint = read.Result ?? new CosmicHolonMigrationCheckpoint();
        if (read.Result != null && checkpoint.PlanFingerprint != plan.Fingerprint)
            return Fail<CosmicHolonMigrationReport>("COSMIC_MIGRATION_CHECKPOINT_CONFLICT", "The checkpoint belongs to another plan.");
        var byId = checkpoint.Records.GroupBy(record => record.HolonId).ToDictionary(group => group.Key, group => group.First());
        var duplicates = checkpoint.Records.GroupBy(record => record.HolonId).Where(group => group.Count() > 1).Select(group => group.Key).ToArray();
        var planned = new HashSet<Guid>(plan.HolonIds);

        async Task<HashSet<Guid>> Children(IOASISStorageProvider store, Guid parent)
        {
            var loaded = await store.LoadHolonsForParentAsync(parent, loadChildren: false, recursive: false).ConfigureAwait(false);
            return loaded.IsError || loaded.Result == null ? new HashSet<Guid>()
                : loaded.Result.Where(child => child != null && planned.Contains(child.Id)).Select(child => child.Id).ToHashSet();
        }

        var rows = new List<CosmicHolonMigrationRecordReconciliation>();
        foreach (var id in plan.HolonIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var left = await source.LoadHolonAsync(id, loadChildren: false).ConfigureAwait(false);
            var right = await target.LoadHolonAsync(id, loadChildren: false).ConfigureAwait(false);
            var s = left.IsError ? null : left.Result; var t = right.IsError ? null : right.Result;
            string sd = s == null ? null : RecordDigest(s, plan.TargetAuthority), td = t == null ? null : RecordDigest(t, plan.TargetAuthority);
            var receiptCommitted = false;
            if (s != null)
            {
                var request = RequestFor(plan, s);
                var receipt = await receiver.ReadReplicaInitializationOutcomeAsync(request, cancellationToken).ConfigureAwait(false);
                receiptCommitted = !receipt.IsError && receipt.Result.ReceiptState == ConditionalHolonReceiptState.Committed
                    && (!byId.TryGetValue(id, out var retained) || retained.ReceiptDigest == receipt.Result.ReceiptDigest);
            }
            var childrenEqual = s != null && t != null && (await Children(source, id)).SetEquals(await Children(target, id));
            rows.Add(new CosmicHolonMigrationRecordReconciliation
            {
                HolonId = id, PresentAtSource = s != null, PresentAtTarget = t != null, SourceDigest = sd, TargetDigest = td,
                DigestEqual = sd != null && sd == td,
                RevisionEqual = s != null && t != null && s.Version == t.Version && s.VersionId == t.VersionId && s.PreviousVersionId == t.PreviousVersionId,
                ParentEqual = s != null && t != null && s.ParentHolonId == t.ParentHolonId,
                ChildMembershipEqual = childrenEqual,
                PermissionsEqual = s != null && t != null && s.CreatedByAvatarId == t.CreatedByAvatarId && s.IsPublic == t.IsPublic
                    && s.CreatedByAvatarId == plan.OwnerId,
                ReceiptCommitted = receiptCommitted,
                CheckpointDigestEqual = byId.TryGetValue(id, out var entry) && entry.SourceDigest == sd && entry.TargetDigest == td
            });
        }
        return new OASISResult<CosmicHolonMigrationReport>(new CosmicHolonMigrationReport
        {
            MigrationId = plan.MigrationId, PlanFingerprint = plan.Fingerprint, SourceAuthority = plan.SourceAuthority,
            TargetAuthority = plan.TargetAuthority, Planned = plan.HolonIds.Count, CheckpointedRecords = checkpoint.Records.Count,
            CompletedBatches = checkpoint.CompletedBatches, Attempts = checkpoint.Attempts, InitializationsThisRun = initializationsThisRun,
            RecoveredFromReceiptsThisRun = recoveredThisRun, Records = rows, DuplicateCheckpointEntries = duplicates
        }) { IsLoaded = true };
    }
}
