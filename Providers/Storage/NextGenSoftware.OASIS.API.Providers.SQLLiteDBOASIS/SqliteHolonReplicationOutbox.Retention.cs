using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

public sealed partial class SqliteHolonReplicationOutbox : IHolonReplicationOutboxRetention
{
    public Task<OASISResult<int>> PurgeConfirmedAsync(DateTime completedBeforeUtc, int maximumOperations,
        CancellationToken cancellationToken = default)
        => Execute(() =>
        {
            if (completedBeforeUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("A UTC cutoff is required.", nameof(completedBeforeUtc));
            if (maximumOperations <= 0) throw new ArgumentOutOfRangeException(nameof(maximumOperations));
            using var connection = Open();
            using var transaction = connection.BeginTransaction(deferred: false);
            ValidateSource(connection, transaction);
            var operations = new List<string>();
            using (var query = connection.CreateCommand())
            {
                query.Transaction = transaction;
                query.CommandText = "SELECT OperationId FROM CosmicHolonOutbox GROUP BY OperationId "
                    + "HAVING SUM(DeliveryState<>'Completed')=0 AND MIN(CompletedAtUtcTicks)>0 AND MAX(CompletedAtUtcTicks)<$before LIMIT $limit";
                query.Parameters.AddWithValue("$before", completedBeforeUtc.Ticks);
                query.Parameters.AddWithValue("$limit", maximumOperations);
                using var reader = query.ExecuteReader();
                while (reader.Read()) operations.Add(reader.GetString(0));
            }
            foreach (var operation in operations)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var delete = connection.CreateCommand();
                delete.Transaction = transaction;
                delete.CommandText = "DELETE FROM CosmicHolonOutboxInitializationCompletion WHERE Sequence IN "
                    + "(SELECT Sequence FROM CosmicHolonOutbox WHERE OperationId=$operation);"
                    + "DELETE FROM CosmicHolonOutbox WHERE OperationId=$operation;"
                    // A unit-of-work replay counts its part receipts, so a part named by a parent receipt stays.
                    + "DELETE FROM CosmicWriteReceipt WHERE OperationId=$operation AND NOT EXISTS(SELECT 1 FROM CosmicWriteReceipt p "
                    + "WHERE json_extract(p.ResultJson,'$.save')=$operation OR json_extract(p.ResultJson,'$.delete')=$operation);";
                delete.Parameters.AddWithValue("$operation", operation);
                delete.ExecuteNonQuery();
            }
            transaction.Commit();
            return new OASISResult<int>(operations.Count);
        }, cancellationToken);
}
