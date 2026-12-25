using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using INode = Neo4j.Driver.INode;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public sealed partial class NeoHolonReplicationOutbox : IHolonReplicationUnfinishedRecords
{
    public Task<OASISResult<HolonReplicationUnfinished>> ReadUnfinishedRecordsAsync(CosmicStorageIdentity target,
        int maximumObligations, CancellationToken cancellationToken = default)
        => Execute(async tx => {
            var records = new HashSet<Guid>();
            var complete = true;
            var mine = 0;
            // Obligations for other hosts' files are passed over, one route at a time, without using up the limit.
            var others = new HashSet<string>(StringComparer.Ordinal);
            var cursor = await tx.RunAsync("MATCH (o:CosmicHolonOutbox) WHERE o.DeliveryState<>'Completed' "
                + "AND (o.TargetId=$unbound OR o.TargetId STARTS WITH $prefix) RETURN o ORDER BY o.Sequence",
                new { unbound = HolonReplicationRoutes.TargetId(target.Authority),
                    prefix = "hyperdrive-target-v2:" + target.Authority + ":" }).ConfigureAwait(false);
            while (complete && await cursor.FetchAsync().ConfigureAwait(false))
            {
                var row = cursor.Current["o"].As<INode>();
                var targetId = Text(row, "TargetId");
                if (others.Contains(targetId)) continue;
                try
                {
                    var route = ValidatePayload(row, ValidateRow(row).Operation);
                    if (route == null) { complete = false; break; }
                    if (route.TargetStorage.BindingFingerprint != target.BindingFingerprint) { others.Add(targetId); continue; }
                    if (++mine > maximumObligations) { complete = false; break; }
                    records.UnionWith(HolonDeliveryOrdering.Records(Text(row, "PayloadJson"), targetId));
                }
                catch (InvalidDataException) { complete = false; break; }
            }
            // A change received from another store and not queued onward may be missing from that replica.
            if (complete)
            {
                var received = await (await tx.RunAsync("MATCH (r:CosmicReplicaHead) WHERE r.SourceId IS NOT NULL "
                    + "AND r.SourceId<>$source AND coalesce(r.Forwarded,false)=false RETURN r.HolonId AS id LIMIT $limit",
                    new { source = HolonReplicationRouteBinding.NativeSourceId(target), limit = (long)maximumObligations + 1 })
                    .ConfigureAwait(false)).ToListAsync().ConfigureAwait(false);
                if (received.Count > maximumObligations) complete = false;
                else records.UnionWith(received.Select(head => Guid.Parse(head["id"].As<string>())));
            }
            return (new OASISResult<HolonReplicationUnfinished>(new HolonReplicationUnfinished(records, complete)), false);
        }, () => {
            ArgumentNullException.ThrowIfNull(target);
            if (maximumObligations < 1) throw new ArgumentOutOfRangeException(nameof(maximumObligations));
        }, cancellationToken);

    /// <summary>This instance must be bound to the replica store: the binding check shares the write's transaction.</summary>
    internal Task<OASISResult<bool>> ConfirmCaughtUpAsync(HolonReplicationRouteBinding route, DateTime confirmedAtUtc,
        HolonReplicationUnfinished unfinished, CancellationToken cancellationToken)
        => Execute(async tx => {
            var row = await (await tx.RunAsync("MERGE (m:CosmicReplicaCaughtUp {SourceAuthority:$authority}) "
                + "SET m.__oasisLock=true REMOVE m.__oasisLock RETURN m",
                new { authority = route.SourceStorage.Authority.ToString() }).ConfigureAwait(false))
                .SingleAsync().ConfigureAwait(false);
            var mark = row["m"].As<INode>();
            if (mark.Properties.ContainsKey("ConfirmedAtUtcTicks") && Long(mark, "ConfirmedAtUtcTicks") > confirmedAtUtc.Ticks)
                return (new OASISResult<bool>(true), false);
            await (await tx.RunAsync("MATCH (m:CosmicReplicaCaughtUp {SourceAuthority:$authority}) "
                + "SET m.SourceBinding=$source, m.TargetBinding=$target, m.ConfirmedAtUtcTicks=$at, "
                + "m.IsComplete=$complete, m.Records=$records",
                new { authority = route.SourceStorage.Authority.ToString(), source = route.SourceStorage.BindingFingerprint,
                    target = route.TargetStorage.BindingFingerprint, at = confirmedAtUtc.Ticks, complete = unfinished.IsComplete,
                    records = unfinished.Records.Select(id => id.ToString("D")).ToArray() }).ConfigureAwait(false))
                .ConsumeAsync().ConfigureAwait(false);
            return (new OASISResult<bool>(true), true);
        }, () => {
            ArgumentNullException.ThrowIfNull(unfinished);
            if (_expectedSource == null || route.TargetStorage.BindingFingerprint != _expectedSource.BindingFingerprint)
                throw new ArgumentException("This store is not the route's target.", nameof(route));
            if (confirmedAtUtc.Kind != DateTimeKind.Utc)
                throw new ArgumentException("A UTC confirmation time is required.", nameof(confirmedAtUtc));
        }, cancellationToken);

    internal Task<OASISResult<HolonReplicaCaughtUpMark>> ReadCaughtUpMarkAsync(ProviderType sourceAuthority,
        CancellationToken cancellationToken)
        => Execute(async tx => {
            var rows = await (await tx.RunAsync("MATCH (m:CosmicReplicaCaughtUp {SourceAuthority:$authority}) RETURN m",
                new { authority = sourceAuthority.ToString() }).ConfigureAwait(false)).ToListAsync().ConfigureAwait(false);
            if (rows.Count == 0)
                return (new OASISResult<HolonReplicaCaughtUpMark> { Message = "This store has no caught-up mark for that source." }, false);
            if (rows.Count != 1) throw new InvalidDataException("Invalid caught-up mark.");
            var mark = rows[0]["m"].As<INode>();
            if (Text(mark, "SourceBinding") is not { } source || Text(mark, "TargetBinding") is not { } target
                || !mark.Properties.TryGetValue("IsComplete", out var complete) || complete is not bool isComplete
                || !mark.Properties.TryGetValue("Records", out var records) || records is not IEnumerable list)
                throw new InvalidDataException("Invalid caught-up mark.");
            return (new OASISResult<HolonReplicaCaughtUpMark>(new HolonReplicaCaughtUpMark(sourceAuthority, source, target,
                new DateTime(Long(mark, "ConfirmedAtUtcTicks"), DateTimeKind.Utc),
                new HolonReplicationUnfinished(list.Cast<object>().Select(id => Guid.Parse((string)id)).ToList(), isComplete))), false);
        }, () => { }, cancellationToken);
}
