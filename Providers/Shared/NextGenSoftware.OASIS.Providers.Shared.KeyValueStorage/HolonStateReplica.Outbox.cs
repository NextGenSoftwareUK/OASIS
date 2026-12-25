using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

public sealed partial class HolonStateReplica
{
    public IHolonReplicationRouteInventoryOutbox Outbox(CosmicStorageIdentity source) => new StateOutbox(this, source);

    /// <summary>Queued in the same commit as the records: one obligation for each route.</summary>
    private void Enqueue(Unit unit, ConditionalHolonPlan plan, IEnumerable<IHolon> acknowledged, DateTime committedAtUtc)
    {
        var enrollment = plan.ReplicationEnrollment;
        var operation = plan.OperationId.ToString("D");
        Approve(unit, enrollment, plan.OperationId);
        var payload = CommittedHolonReplicaPayload.Capture(new CommittedHolonReplicaRequest(
            plan.OperationId, enrollment.SourceId, plan.Authority, plan.ActorId, plan.Operation,
            acknowledged, plan.SaveChildren, plan.Recursive, plan.MaxChildDepth, enrollment.NativeRoutes));
        var deliveries = unit.Section("outbox");
        var sequence = (long?)unit.State["sequence"] ?? 0;
        foreach (var route in enrollment.NativeRoutes)
        {
            sequence = checked(sequence + 1);
            deliveries.Add(sequence.ToString(CultureInfo.InvariantCulture), new JObject
            {
                ["operation"] = operation,
                ["target"] = route.TargetId,
                ["payload"] = payload,
                ["digest"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))),
                ["committedAtUtcTicks"] = committedAtUtc.Ticks,
                ["state"] = nameof(HolonDeliveryState.Pending),
                ["attempts"] = 0
            });
        }
        unit.State["sequence"] = sequence;
        unit.Changed = true;
    }

    private static HolonReplicationDestinationBinding Destination(Unit unit, CosmicStorageIdentity source, ProviderType target)
    {
        var row = unit.Section("destinations")[target.ToString()];
        return row == null ? null
            : HolonDestinationBindingRecord.Read((string)row["record"], (string)row["digest"], source, target);
    }

    /// <summary>One approved destination for each target authority. An approval is never replaced.</summary>
    private static int Approve(Unit unit, HolonReplicationEnrollment enrollment, Guid operation)
    {
        var added = 0;
        foreach (var proposed in enrollment.NativeRoutes)
        {
            var target = proposed.TargetStorage.Authority;
            var known = Destination(unit, proposed.SourceStorage, target);
            if (known != null)
            {
                if (known.Route.TargetStorage.BindingFingerprint != proposed.TargetStorage.BindingFingerprint)
                    throw new HolonDestinationRebindRequiredException();
                continue;
            }
            var record = HolonDestinationBindingRecord.Capture(new HolonReplicationDestinationBinding(proposed, operation, operation));
            unit.Section("destinations")[target.ToString()] = new JObject
            { ["record"] = record, ["digest"] = HolonDestinationBindingRecord.Digest(record) };
            unit.Changed = true;
            added++;
        }
        return added;
    }

    private sealed class StateOutbox(HolonStateReplica replica, CosmicStorageIdentity source)
        : IHolonReplicationRouteInventoryOutbox, IHolonReplicationDestinationApprover, IHolonReplicationUnfinishedRecords,
            IHolonReplicationOperationInventoryOutbox
    {
        private Task<OASISResult<T>> ExecuteAsync<T>(Func<Unit, T> work, CancellationToken token)
            => replica.ResultAsync(unit =>
            {
                replica.RequireStorage(unit, source, "COSMIC_OUTBOX_SOURCE_STORAGE_BINDING_MISMATCH");
                return work(unit);
            }, "COSMIC_OUTBOX_OPERATION_FAILED", token);

        private static long Sequence(JProperty entry) => long.Parse(entry.Name, CultureInfo.InvariantCulture);
        private static HolonDeliveryState State(JToken row) => Enum.Parse<HolonDeliveryState>((string)row["state"]);
        private static IEnumerable<JProperty> Unfinished(Unit unit) => unit.Section("outbox").Properties()
            .Where(entry => State(entry.Value) != HolonDeliveryState.Completed).OrderBy(Sequence);
        private static JProperty Head(Unit unit, string target)
            => Unfinished(unit).FirstOrDefault(entry => (string)entry.Value["target"] == target);

        private CommittedHolonReplicaRequest ReadPayload(JToken row)
        {
            var payload = (string)row["payload"];
            if (HolonRecoveryEvidenceJson.Digest(payload) != (string)row["digest"])
                throw new InvalidDataException("The outbox payload checksum differs.");
            var request = CommittedHolonReplicaPayload.ReadForTarget(payload, (string)row["target"]);
            if (request.OperationId != Guid.Parse((string)row["operation"]) || request.SourceAuthority != replica._authority)
                throw new InvalidDataException("The delivery identity differs from its payload.");
            return request;
        }

        private HolonDeliveryInspection Inspect(JProperty entry)
        {
            if (entry == null) return null;
            var row = entry.Value;
            var target = (string)row["target"];
            var state = State(row);
            var route = ReadPayload(row).NativeRoutes.Single(binding => binding.TargetId == target);
            if (route.SourceStorage.BindingFingerprint != source.BindingFingerprint)
                throw new InvalidDataException("The delivery source differs from its store.");
            return new(Sequence(entry), Guid.Parse((string)row["operation"]), target, state, (int)row["attempts"],
                (string)row["error"], (string)row["message"],
                HolonRecoveryEvidenceJson.ReadStored((string)row["recovery"], (string)row["recoveryDigest"], state), route);
        }

        public Task<OASISResult<HolonDeliveryInspection>> PeekNextAsync(string targetId, CancellationToken cancellationToken = default)
            => ExecuteAsync(unit => Inspect(Head(unit, targetId)), cancellationToken);

        public Task<OASISResult<HolonDeliveryInspection>> InspectAsync(long sequence, CancellationToken cancellationToken = default)
            => ExecuteAsync(unit => Inspect(unit.Section("outbox").Property(sequence.ToString(CultureInfo.InvariantCulture))),
                cancellationToken);

        public Task<OASISResult<HolonReplicationRoutePage>> ReadRouteHeadsAsync(int pageSize = 64,
            string afterTargetId = null, CancellationToken cancellationToken = default)
            => ExecuteAsync(unit =>
            {
                HolonReplicationRoutePage.ValidateRequest(pageSize, afterTargetId);
                var heads = new SortedDictionary<string, JProperty>(
                    Comparer<string>.Create(HolonReplicationRoutePage.CompareTargetIds));
                foreach (var entry in Unfinished(unit))
                {
                    var target = (string)entry.Value["target"];
                    if (afterTargetId != null && HolonReplicationRoutePage.CompareTargetIds(target, afterTargetId) <= 0) continue;
                    heads.TryAdd(target, entry);
                }
                return new HolonReplicationRoutePage(heads.Values.Take(pageSize).Select(Inspect), heads.Count > pageSize);
            }, cancellationToken);

        /// <summary>The oldest due obligation that names no record an earlier unfinished one names.</summary>
        public Task<OASISResult<HolonDeliveryClaim>> ClaimNextAsync(string targetId, string workerId, TimeSpan leaseDuration,
            CancellationToken cancellationToken = default)
            => ExecuteAsync(unit =>
            {
                ValidateDuration(leaseDuration);
                if (string.IsNullOrWhiteSpace(targetId) || string.IsNullOrWhiteSpace(workerId) || workerId.Length > 256)
                    throw new ArgumentException("A target and worker identity are required.");
                var now = DateTime.UtcNow;
                var blocked = new HashSet<Guid>();
                foreach (var entry in Unfinished(unit).Where(entry => (string)entry.Value["target"] == targetId)
                    .Take(HolonDeliveryOrdering.Window))
                {
                    var row = (JObject)entry.Value;
                    ReadPayload(row);
                    var payload = (string)row["payload"];
                    var named = HolonDeliveryOrdering.Records(payload, targetId);
                    if (State(row) == HolonDeliveryState.ReconciliationRequired || (long?)row["leaseUntil"] > now.Ticks
                        || (long?)row["retryAt"] > now.Ticks || named.Overlaps(blocked))
                    {
                        blocked.UnionWith(named);
                        continue;
                    }
                    var lease = Guid.NewGuid();
                    var until = now.Add(leaseDuration);
                    var attempts = checked((int)row["attempts"] + 1);
                    row["state"] = nameof(HolonDeliveryState.InFlight);
                    row["lease"] = lease.ToString("D");
                    row["worker"] = workerId;
                    row["leaseUntil"] = until.Ticks;
                    row["attempts"] = attempts;
                    unit.Changed = true;
                    return new HolonDeliveryClaim(Sequence(entry), Guid.Parse((string)row["operation"]), targetId,
                        workerId, lease, payload, attempts, until);
                }
                return null;
            }, cancellationToken);

        private async Task<OASISResult<bool>> OwnedAsync(HolonDeliveryClaim claim, Action<JObject, DateTime> change,
            CancellationToken token)
        {
            var result = await ExecuteAsync(unit =>
            {
                ArgumentNullException.ThrowIfNull(claim);
                var now = DateTime.UtcNow;
                var row = unit.Section("outbox")[claim.Sequence.ToString(CultureInfo.InvariantCulture)] as JObject;
                if (row == null || State(row) != HolonDeliveryState.InFlight || !((long?)row["leaseUntil"] > now.Ticks)
                    || (string)row["operation"] != claim.OperationId.ToString("D") || (string)row["target"] != claim.TargetId
                    || (string)row["lease"] != claim.LeaseToken.ToString("D") || (string)row["worker"] != claim.WorkerId)
                    return false;
                change(row, now);
                unit.Changed = true;
                return true;
            }, token).ConfigureAwait(false);
            if (!result.IsError && !result.Result)
                return new OASISResult<bool> { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_OUTBOX_LEASE_LOST",
                    Message = "The obligation is no longer owned by this unexpired lease." };
            return result;
        }

        private static void ValidateDuration(TimeSpan duration)
        {
            if (duration <= TimeSpan.Zero || duration > TimeSpan.FromHours(1))
                throw new ArgumentOutOfRangeException(nameof(duration));
        }

        public Task<OASISResult<bool>> RenewAsync(HolonDeliveryClaim claim, TimeSpan leaseDuration,
            CancellationToken cancellationToken = default)
            => OwnedAsync(claim, (row, now) =>
            {
                ValidateDuration(leaseDuration);
                row["leaseUntil"] = Math.Max((long)row["leaseUntil"], now.Add(leaseDuration).Ticks);
            }, cancellationToken);

        public Task<OASISResult<bool>> FinishAsync(HolonDeliveryClaim claim, HolonDeliveryOutcome outcome,
            string errorCode = null, string message = null, DateTime? nextAttemptUtc = null,
            CancellationToken cancellationToken = default)
            => FinishCoreAsync(claim, outcome, null, errorCode, message, nextAttemptUtc, cancellationToken);

        public Task<OASISResult<bool>> FinishWithRecoveryAsync(HolonDeliveryClaim claim, HolonDeliveryOutcome outcome,
            HolonDeliveryRecoveryEvidence recoveryEvidence, string errorCode = null, string message = null,
            DateTime? nextAttemptUtc = null, CancellationToken cancellationToken = default)
            => FinishCoreAsync(claim, outcome, recoveryEvidence ?? throw new ArgumentNullException(nameof(recoveryEvidence)),
                errorCode, message, nextAttemptUtc, cancellationToken);

        private Task<OASISResult<bool>> FinishCoreAsync(HolonDeliveryClaim claim, HolonDeliveryOutcome outcome,
            HolonDeliveryRecoveryEvidence evidence, string errorCode, string message, DateTime? nextAttemptUtc,
            CancellationToken token)
            => OwnedAsync(claim, (row, now) =>
            {
                var state = outcome switch
                {
                    HolonDeliveryOutcome.Completed => HolonDeliveryState.Completed,
                    HolonDeliveryOutcome.Retry => HolonDeliveryState.Pending,
                    HolonDeliveryOutcome.ReconciliationRequired => HolonDeliveryState.ReconciliationRequired,
                    _ => throw new ArgumentOutOfRangeException(nameof(outcome))
                };
                if ((outcome == HolonDeliveryOutcome.Completed && (errorCode != null || message != null))
                    || (outcome != HolonDeliveryOutcome.Completed
                        && (string.IsNullOrWhiteSpace(errorCode) || errorCode.Length > 128 || message?.Length > 4096))
                    || (outcome == HolonDeliveryOutcome.Retry
                        ? nextAttemptUtc?.Kind != DateTimeKind.Utc || nextAttemptUtc <= now : nextAttemptUtc != null)
                    || (evidence?.RequiresNativeReconciliation == true && state != HolonDeliveryState.ReconciliationRequired))
                    throw new ArgumentException("Delivery diagnostics and retry time must match the outcome.");
                row["state"] = state.ToString();
                row.Remove("lease");
                row.Remove("worker");
                row.Remove("leaseUntil");
                row["retryAt"] = nextAttemptUtc?.Ticks ?? 0;
                row["error"] = errorCode;
                row["message"] = message;
                var recovery = evidence == null ? null : HolonRecoveryEvidenceJson.Write(evidence);
                row["recovery"] = recovery;
                row["recoveryDigest"] = recovery == null ? null : HolonRecoveryEvidenceJson.Digest(recovery);
            }, token);

        public Task<OASISResult<HolonReplicationDestinationBinding>> ReadDestinationBindingAsync(ProviderType targetAuthority,
            CancellationToken cancellationToken = default)
            => ExecuteAsync(unit => Destination(unit, source, targetAuthority), cancellationToken);

        public Task<OASISResult<int>> ApproveDestinationsAsync(HolonReplicationEnrollment enrollment,
            CancellationToken cancellationToken = default)
            => ExecuteAsync(unit =>
            {
                ArgumentNullException.ThrowIfNull(enrollment);
                if (enrollment.NativeRoutes.Any(route => route.SourceStorage.BindingFingerprint != source.BindingFingerprint))
                    throw new ArgumentException("Every approved route must start at this store.", nameof(enrollment));
                return Approve(unit, enrollment, Guid.NewGuid());
            }, cancellationToken);

        public Task<OASISResult<HolonReplicationUnfinished>> ReadUnfinishedRecordsAsync(CosmicStorageIdentity target,
            int maximumObligations, CancellationToken cancellationToken = default)
            => ExecuteAsync(unit =>
            {
                ArgumentNullException.ThrowIfNull(target);
                if (maximumObligations < 1) throw new ArgumentOutOfRangeException(nameof(maximumObligations));
                var prefix = "hyperdrive-target-v2:" + target.Authority + ":";
                var records = new HashSet<Guid>();
                var count = 0;
                foreach (var entry in Unfinished(unit))
                {
                    var targetId = (string)entry.Value["target"];
                    if (!targetId.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    var route = ReadPayload(entry.Value).NativeRoutes.Single(binding => binding.TargetId == targetId);
                    if (route.TargetStorage.BindingFingerprint != target.BindingFingerprint) continue;
                    if (++count > maximumObligations) return new HolonReplicationUnfinished(records, false);
                    records.UnionWith(HolonDeliveryOrdering.Records((string)entry.Value["payload"], targetId));
                }
                // A change received from another store is not passed on to that replica.
                var from = HolonReplicationRouteBinding.NativeSourceId(target);
                count = 0;
                foreach (var head in unit.Section("replicaHeads").Properties())
                {
                    if ((string)head.Value["source"] == from) continue;
                    if (++count > maximumObligations) return new HolonReplicationUnfinished(records, false);
                    records.Add(Guid.Parse(head.Name));
                }
                return new HolonReplicationUnfinished(records, true);
            }, cancellationToken);

        public Task<OASISResult<HolonReplicationOperationPage>> ReadOperationObligationsAsync(
            HolonReplicationOperationReadRequest request, CancellationToken cancellationToken = default)
            => ExecuteAsync(unit =>
            {
                if (request == null || request.ExpectedSource.BindingFingerprint != source.BindingFingerprint)
                    throw new ArgumentException("An exact explicitly bound source operation is required.");
                var operation = request.OperationId.ToString("D");
                var obligations = new List<HolonReplicationOperationObligation>();
                foreach (var entry in unit.Section("outbox").Properties()
                    .Where(entry => (string)entry.Value["operation"] == operation))
                {
                    if (obligations.Count == 256)
                        throw new InvalidDataException("One operation enrolled more than 256 deliveries.");
                    var payload = ReadPayload(entry.Value);
                    var row = entry.Value;
                    obligations.Add(HolonReplicationOperationObservation.Capture(Inspect(entry), payload.SourceId,
                        replica._authority, payload.ActorId, (string)row["digest"], (string)row["lease"],
                        (string)row["worker"], (long?)row["leaseUntil"] ?? 0, (long?)row["retryAt"] ?? 0, 0,
                        (string)row["recoveryDigest"]));
                }
                var page = obligations
                    .Where(obligation => request.AfterTargetId == null
                        || HolonReplicationRoutePage.CompareTargetIds(obligation.TargetId, request.AfterTargetId) > 0)
                    .OrderBy(obligation => obligation.TargetId,
                        Comparer<string>.Create(HolonReplicationRoutePage.CompareTargetIds))
                    .Take(request.PageSize + 1).ToArray();
                return new HolonReplicationOperationPage(request, page.Take(request.PageSize), page.Length > request.PageSize,
                    HolonReplicaHeadReadConsistency.NativeSnapshot);
            }, cancellationToken);
    }
}
