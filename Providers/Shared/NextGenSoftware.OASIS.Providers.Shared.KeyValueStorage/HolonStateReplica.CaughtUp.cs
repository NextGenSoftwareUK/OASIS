using System;
using System.Collections.Generic;
using System.Linq;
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
    public Task<OASISResult<bool>> ConfirmCaughtUpAsync(HolonReplicationRouteBinding route, DateTime confirmedAtUtc,
        HolonReplicationUnfinished unfinished, CancellationToken cancellationToken = default)
        => ResultAsync(unit =>
        {
            ArgumentNullException.ThrowIfNull(route);
            ArgumentNullException.ThrowIfNull(unfinished);
            if (confirmedAtUtc.Kind != DateTimeKind.Utc)
                throw new ArgumentException("A UTC confirmation time is required.", nameof(confirmedAtUtc));
            RequireStorage(unit, route.TargetStorage, "COSMIC_REPLICA_STORAGE_BINDING_MISMATCH");
            var marks = unit.Section("caughtUp");
            var key = route.SourceStorage.Authority.ToString();
            if (marks[key] != null && (long)marks[key]["at"] > confirmedAtUtc.Ticks) return true;
            marks[key] = new JObject
            {
                ["source"] = route.SourceStorage.BindingFingerprint,
                ["target"] = route.TargetStorage.BindingFingerprint,
                ["at"] = confirmedAtUtc.Ticks,
                ["complete"] = unfinished.IsComplete,
                ["records"] = new JArray(unfinished.Records.Select(id => id.ToString("D")))
            };
            unit.Changed = true;
            return true;
        }, "COSMIC_REPLICA_CAUGHT_UP_FAILED", cancellationToken);

    public async Task<OASISResult<HolonReplicaCaughtUpMark>> ReadCaughtUpMarkAsync(ProviderType sourceAuthority,
        CancellationToken cancellationToken = default)
    {
        var result = await ResultAsync(unit =>
        {
            var mark = unit.Section("caughtUp")[sourceAuthority.ToString()];
            return mark == null ? null : new HolonReplicaCaughtUpMark(sourceAuthority, (string)mark["source"],
                (string)mark["target"], new DateTime((long)mark["at"], DateTimeKind.Utc), new HolonReplicationUnfinished(
                    mark["records"].Select(id => Guid.Parse((string)id)), (bool)mark["complete"]));
        }, "COSMIC_REPLICA_CAUGHT_UP_FAILED", cancellationToken).ConfigureAwait(false);
        if (!result.IsError && result.Result == null) result.Message = "This store has no caught-up mark for that source.";
        return result;
    }

    // ---- Refill ----

    public Task<IReadOnlyList<Guid>> ReadHolonIdsAfterAsync(Guid after, int take, CancellationToken cancellationToken = default)
        => RunAsync<IReadOnlyList<Guid>>(unit =>
        {
            var cursor = after == Guid.Empty ? string.Empty : after.ToString("D");
            return unit.RecordIds().Select(id => id.ToString("D"))
                .Where(id => string.CompareOrdinal(id, cursor) > 0).OrderBy(id => id, StringComparer.Ordinal)
                .Take(take).Select(Guid.Parse).ToArray();
        }, cancellationToken);

    public IHolonReplicaRefillSession OpenRefillSession() => new RefillSession(this);

    private sealed class RefillSession(HolonStateReplica replica) : IHolonReplicaRefillSession
    {
        public async Task<OASISResult<IHolon>> LoadHolonAsync(Guid id)
        {
            var loaded = await replica.ResultAsync(unit => (IHolon)unit.Read(id), "COSMIC_REPLICA_READ_FAILED", default)
                .ConfigureAwait(false);
            if (!loaded.IsError && loaded.Result == null)
            {
                loaded.IsError = true;
                loaded.ErrorCode = OASISResultErrorCodes.RecordNotFound;
                loaded.Message = "No record has that id.";
            }
            return loaded;
        }

        public Task<OASISResult<IEnumerable<IHolon>>> InitializeAsync(CommittedHolonReplicaRequest request,
            CosmicStorageIdentity expectedStorage, CancellationToken cancellationToken = default)
            => replica.FillAsync(request, expectedStorage, null, cancellationToken);

        public Task<OASISResult<IEnumerable<IHolon>>> RefreshAsync(CommittedHolonReplicaRequest request,
            CosmicStorageIdentity expectedStorage, Guid replacesVersionId, CancellationToken cancellationToken = default)
            => replica.FillAsync(request, expectedStorage, replacesVersionId, cancellationToken);

        public void Dispose() { }
    }

    /// <summary>A first copy of records the store lacks, or, with <paramref name="replaces"/>, a newer copy of a record
    /// that is still at that version and has no unfinished change of this store's own.</summary>
    private async Task<OASISResult<IEnumerable<IHolon>>> FillAsync(CommittedHolonReplicaRequest request,
        CosmicStorageIdentity expectedStorage, Guid? replaces, CancellationToken cancellationToken)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(expectedStorage);
            CommittedHolonReplicaPlan.ValidateNativeDestination(request, expectedStorage);
            var plan = replaces == null ? CommittedHolonReplicaPlan.CreateInitialBaseline(request, _authority)
                : CommittedHolonReplicaPlan.Create(request, _authority);
            var roots = await RunAsync<IEnumerable<IHolon>>(unit =>
            {
                RequireStorage(unit, expectedStorage, "COSMIC_REPLICA_STORAGE_BINDING_MISMATCH");
                var operationId = plan.OperationId.ToString("D");
                var receipt = unit.Section("replicaReceipts")[operationId];
                if (receipt != null) return ConditionalHolonReceipt.Read((string)receipt, plan);
                var queued = unit.Section("outbox").Properties()
                    .Where(entry => (string)entry.Value["state"] != nameof(HolonDeliveryState.Completed))
                    .SelectMany(entry => HolonDeliveryOrdering.Records((string)entry.Value["payload"],
                        (string)entry.Value["target"])).ToHashSet();
                foreach (var node in plan.Nodes)
                {
                    var id = node.Snapshot.Id;
                    var current = unit.Read(id);
                    var allowed = replaces == null
                        ? current == null && unit.Section("deleted")[id.ToString("D")] == null
                        : current != null && current.VersionId == replaces && !queued.Contains(id);
                    if (!allowed) throw new LineageConflictException("The record changed here: " + id);
                }
                return Store(unit, plan, operationId);
            }, cancellationToken).ConfigureAwait(false);
            return Applied(roots, plan);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception cause) { return Failure<IEnumerable<IHolon>>("COSMIC_REPLICA_WRITE_FAILED", cause); }
    }
}
