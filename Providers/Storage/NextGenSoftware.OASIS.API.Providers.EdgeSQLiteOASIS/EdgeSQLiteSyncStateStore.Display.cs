using System;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS
{
    public sealed partial class EdgeSQLiteSyncStateStore
    {
        /// <summary>Cache a non-sensitive display projection, separate from authoritative gameplay and replication.</summary>
        public async Task CacheDisplayAsync(Guid avatarId, string category, string payload,
            CancellationToken token = default)
        {
            ValidatePartition(avatarId, category);
            if (payload == null || payload.Length > 2097152) throw new ArgumentException("Invalid display payload.");
            using (var db = await OpenAsync(token).ConfigureAwait(false))
            using (var cmd = db.CreateCommand())
            {
                cmd.CommandText = @"INSERT INTO edge_display_cache(avatar_id,category,payload)
                    VALUES ($owner,$category,$payload) ON CONFLICT(avatar_id,category)
                    DO UPDATE SET payload=excluded.payload WHERE payload<>excluded.payload";
                cmd.Parameters.AddWithValue("$owner", avatarId.ToString("N"));
                cmd.Parameters.AddWithValue("$category", category);
                cmd.Parameters.AddWithValue("$payload", payload);
                await cmd.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }
        }

        public async Task<string> ReadDisplayAsync(Guid avatarId, string category, CancellationToken token = default)
        {
            ValidatePartition(avatarId, category);
            using (var db = await OpenAsync(token).ConfigureAwait(false))
            using (var cmd = db.CreateCommand())
            {
                cmd.CommandText = @"SELECT payload FROM edge_display_cache WHERE avatar_id=$owner AND category=$category";
                cmd.Parameters.AddWithValue("$owner", avatarId.ToString("N"));
                cmd.Parameters.AddWithValue("$category", category);
                return await cmd.ExecuteScalarAsync(token).ConfigureAwait(false) as string;
            }
        }
    }
}
