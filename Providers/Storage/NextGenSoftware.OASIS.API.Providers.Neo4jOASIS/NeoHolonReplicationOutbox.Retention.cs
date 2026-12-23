using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public sealed partial class NeoHolonReplicationOutbox : IHolonReplicationOutboxRetention
{
    public Task<OASISResult<int>> PurgeConfirmedAsync(DateTime completedBeforeUtc, int maximumOperations,
        CancellationToken cancellationToken = default)
        => Execute(async tx =>
        {
            var rows = await (await tx.RunAsync("MATCH (o:CosmicHolonOutbox) "
                + "WITH o.OperationId AS operation, "
                + "sum(CASE WHEN o.DeliveryState='Completed' THEN 0 ELSE 1 END) AS unfinished, "
                + "min(o.CompletedAtUtcTicks) AS first, max(o.CompletedAtUtcTicks) AS last "
                + "WHERE unfinished=0 AND first>0 AND last<$before RETURN operation LIMIT $limit",
                new { before = completedBeforeUtc.Ticks, limit = (long)maximumOperations }).ConfigureAwait(false))
                .ToListAsync().ConfigureAwait(false);
            var operations = rows.Select(row => row["operation"].As<string>()).ToList();
            if (operations.Count == 0) return (new OASISResult<int>(0), false);
            // A unit-of-work replay counts its part receipts, so a part named by a parent receipt stays.
            await (await tx.RunAsync("UNWIND $operations AS operation MATCH (r:CosmicWriteReceipt {OperationId:operation}) "
                + "OPTIONAL MATCH (p:CosmicWriteReceipt) WHERE p.ResultJson CONTAINS ('\"save\":\"'+operation+'\"') "
                + "OR p.ResultJson CONTAINS ('\"delete\":\"'+operation+'\"') "
                + "WITH r, count(p) AS parents WHERE parents=0 DETACH DELETE r", new { operations }).ConfigureAwait(false))
                .ConsumeAsync().ConfigureAwait(false);
            await (await tx.RunAsync("MATCH (o:CosmicHolonOutbox) WHERE o.OperationId IN $operations DETACH DELETE o",
                new { operations }).ConfigureAwait(false)).ConsumeAsync().ConfigureAwait(false);
            return (new OASISResult<int>(operations.Count), true);
        }, () =>
        {
            if (completedBeforeUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("A UTC cutoff is required.", nameof(completedBeforeUtc));
            if (maximumOperations <= 0) throw new ArgumentOutOfRangeException(nameof(maximumOperations));
        }, cancellationToken);
}
