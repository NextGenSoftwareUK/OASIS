using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS
{
    /// <summary>A request awaiting an authenticated online decision. Never grants local authority.</summary>
    public sealed class EdgeDeferredAction
    {
        public Guid TargetId { get; }
        public Guid OperationId { get; }
        public string Action { get; }
        public int Revision { get; }
        public DateTime ExpiresUtc { get; }

        public EdgeDeferredAction(Guid targetId, Guid operationId, string action, int revision, DateTime expiresUtc)
        {
            if (targetId == Guid.Empty || operationId == Guid.Empty || string.IsNullOrWhiteSpace(action) ||
                action.Length > 80 || revision < 0 || expiresUtc.Kind != DateTimeKind.Utc)
                throw new ArgumentException("Invalid deferred action.");
            TargetId = targetId;
            OperationId = operationId;
            Action = action;
            Revision = revision;
            ExpiresUtc = expiresUtc;
        }
    }

    public sealed partial class EdgeSQLiteSyncStateStore
    {
        private static void ValidatePartition(Guid avatarId, string category)
        {
            if (avatarId == Guid.Empty || string.IsNullOrWhiteSpace(category) || category.Length > 80)
                throw new ArgumentException("An avatar and action category are required.");
        }

        // Only one outstanding decision per versioned resource. Never replace a request
        // that could have committed remotely before its acknowledgement was lost.
        public async Task<bool> TryDeferAsync(Guid avatarId, string category, EdgeDeferredAction item,
            CancellationToken token = default)
        {
            ValidatePartition(avatarId, category);
            if (item == null) throw new ArgumentNullException(nameof(item));
            using (var db = await OpenAsync(token).ConfigureAwait(false))
            using (var cmd = db.CreateCommand())
            {
                cmd.CommandText = @"INSERT INTO edge_deferred_actions
                    (avatar_id,category,target_id,operation_id,action,revision,expires_utc)
                    VALUES ($owner,$category,$target,$op,$action,$rev,$expiry) ON CONFLICT DO NOTHING";
                cmd.Parameters.AddWithValue("$owner", avatarId.ToString("N"));
                cmd.Parameters.AddWithValue("$category", category);
                cmd.Parameters.AddWithValue("$target", item.TargetId.ToString("N"));
                cmd.Parameters.AddWithValue("$op", item.OperationId.ToString("N"));
                cmd.Parameters.AddWithValue("$action", item.Action);
                cmd.Parameters.AddWithValue("$rev", item.Revision);
                cmd.Parameters.AddWithValue("$expiry", item.ExpiresUtc.Ticks);
                return await cmd.ExecuteNonQueryAsync(token).ConfigureAwait(false) == 1;
            }
        }

        public async Task<IReadOnlyList<EdgeDeferredAction>> DeferredAsync(Guid avatarId, string category,
            CancellationToken token = default)
        {
            ValidatePartition(avatarId, category);
            using (var db = await OpenAsync(token).ConfigureAwait(false))
            using (var cmd = db.CreateCommand())
            {
                cmd.CommandText = @"SELECT target_id, operation_id, action, revision, expires_utc
                    FROM edge_deferred_actions WHERE avatar_id=$owner AND category=$category ORDER BY rowid";
                cmd.Parameters.AddWithValue("$owner", avatarId.ToString("N"));
                cmd.Parameters.AddWithValue("$category", category);
                var rows = new List<EdgeDeferredAction>();
                using (var reader = await cmd.ExecuteReaderAsync(token).ConfigureAwait(false))
                    while (await reader.ReadAsync(token).ConfigureAwait(false))
                        rows.Add(new EdgeDeferredAction(Guid.Parse(reader.GetString(0)), Guid.Parse(reader.GetString(1)),
                            reader.GetString(2), reader.GetInt32(3), new DateTime(reader.GetInt64(4), DateTimeKind.Utc)));
                return rows;
            }
        }

        public async Task<bool> ResolveDeferredAsync(Guid avatarId, string category, Guid operationId,
            CancellationToken token = default)
        {
            ValidatePartition(avatarId, category);
            using (var db = await OpenAsync(token).ConfigureAwait(false))
            using (var cmd = db.CreateCommand())
            {
                cmd.CommandText = @"DELETE FROM edge_deferred_actions
                    WHERE avatar_id=$owner AND category=$category AND operation_id=$op";
                cmd.Parameters.AddWithValue("$owner", avatarId.ToString("N"));
                cmd.Parameters.AddWithValue("$category", category);
                cmd.Parameters.AddWithValue("$op", operationId.ToString("N"));
                return await cmd.ExecuteNonQueryAsync(token).ConfigureAwait(false) == 1;
            }
        }
    }
}
