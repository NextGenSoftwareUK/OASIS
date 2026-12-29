#nullable disable
using System;
using System.Threading.Tasks;
using Npgsql;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

// Indexes added to tables that may already hold data. PostgreSQL builds them CONCURRENTLY, so writes are not blocked
// (https://www.postgresql.org/docs/current/sql-createindex.html#SQL-CREATEINDEX-CONCURRENTLY).
public partial class PostgreSQLOASIS
{
    internal const string MetadataTokenIndexName = "ix_oasis_holons_metadata_tokens";

    /// <summary>
    /// True when the server has PL/pgSQL exception blocks, GIN indexes over a function result and advisory locks.
    /// A PostgreSQL-wire product without them overrides this and keeps the unindexed metadata filter.
    /// </summary>
    protected virtual bool SupportsMetadataTokenIndex => true;

    // One token per metadata entry: md5 of [key,value] for a string value, of [key] for any value whose text form the
    // database cannot predict (numbers, objects, date-like strings), and '*' for a row jsonb cannot read. Hashing keeps
    // long values inside the GIN key size limit. The function never raises, so it cannot make a write fail.
    private const string CreateMetadataTokenFunction = @"
CREATE OR REPLACE FUNCTION oasis_metadata_tokens_v1(data text) RETURNS text[] LANGUAGE plpgsql IMMUTABLE STRICT AS $function$
DECLARE metadata jsonb;
BEGIN
    metadata := (data::jsonb)->'MetaData';
    IF metadata IS NULL OR jsonb_typeof(metadata) <> 'object' THEN RETURN '{}'; END IF;
    RETURN ARRAY(SELECT CASE WHEN jsonb_typeof(entry.value) = 'string' AND (entry.value #>> '{}') !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}T'
        THEN md5(jsonb_build_array(entry.key, entry.value #>> '{}')::text)
        ELSE md5(jsonb_build_array(entry.key)::text) END FROM jsonb_each(metadata) AS entry);
EXCEPTION WHEN data_exception THEN RETURN ARRAY['*'];
END $function$";

    private async Task EnsureSecondaryIndexesAsync(NpgsqlConnection connection)
    {
        if (!SupportsMetadataTokenIndex)
        {
            foreach (var index in IdentityIndexes)
                await ExecuteSchemaAsync(connection, $"CREATE INDEX IF NOT EXISTS {index.Name} ON {index.Target}");
            return;
        }

        // One builder at a time. Waiting with pg_advisory_lock would hold a snapshot that CONCURRENTLY waits for
        // (a deadlock), so poll with statements that finish.
        while (!(bool)await ScalarSchemaAsync(connection, "SELECT pg_try_advisory_lock(hashtext('oasis_secondary_indexes'))"))
            await Task.Delay(500);
        try
        {
            if (await ScalarSchemaAsync(connection, "SELECT to_regprocedure('oasis_metadata_tokens_v1(text)')::text") is DBNull)
                await ExecuteSchemaAsync(connection, CreateMetadataTokenFunction);
            foreach (var index in IdentityIndexes)
                await EnsureIndexConcurrentlyAsync(connection, index.Name, index.Target);
            await EnsureIndexConcurrentlyAsync(connection, MetadataTokenIndexName,
                "oasis_holons USING gin (oasis_metadata_tokens_v1(data_json))");
        }
        finally
        {
            await ScalarSchemaAsync(connection, "SELECT pg_advisory_unlock(hashtext('oasis_secondary_indexes'))");
        }
    }

    private static readonly (string Name, string Target)[] IdentityIndexes =
    {
        ("ix_oasis_avatars_username_identity", @"oasis_avatars((lower(btrim(username, E' \t\r\n'))))"),
        ("ix_oasis_avatars_email_identity", @"oasis_avatars((lower(btrim(email, E' \t\r\n'))))"),
        ("ix_oasis_avatar_details_username_identity", @"oasis_avatar_details((lower(btrim(username, E' \t\r\n'))))"),
        ("ix_oasis_avatar_details_email_identity", @"oasis_avatar_details((lower(btrim(email, E' \t\r\n'))))")
    };

    // An interrupted concurrent build leaves an invalid index that IF NOT EXISTS would accept, so drop it and rebuild.
    private static async Task EnsureIndexConcurrentlyAsync(NpgsqlConnection connection, string name, string target)
    {
        var valid = await ScalarSchemaAsync(connection,
            $"SELECT (SELECT indisvalid FROM pg_index WHERE indexrelid = to_regclass('{name}'))");
        if (valid is true) return;
        if (valid is false) await ExecuteSchemaAsync(connection, $"DROP INDEX CONCURRENTLY IF EXISTS {name}");
        await ExecuteSchemaAsync(connection, $"CREATE INDEX CONCURRENTLY IF NOT EXISTS {name} ON {target}");
    }

    private static async Task ExecuteSchemaAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection) { CommandTimeout = 0 };
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<object> ScalarSchemaAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }
}
