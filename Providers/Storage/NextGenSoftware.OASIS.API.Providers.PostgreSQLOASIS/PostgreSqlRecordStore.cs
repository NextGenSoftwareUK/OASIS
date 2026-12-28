using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

/// <summary>
/// HyperDrive's record store on PostgreSQL and the providers built on it. One table, oasis_records; ids are kept as
/// UTF-8 bytes so listing order and prefix ranges are bytewise on every server, whatever its collation.
/// Create and replace are single statements, so PostgreSQL gives each exactly one winner:
/// https://www.postgresql.org/docs/current/sql-insert.html (ON CONFLICT) and
/// https://www.postgresql.org/docs/current/transaction-iso.html (a waiting UPDATE re-checks its WHERE clause).
/// </summary>
public partial class PostgreSQLOASIS : IOASISRecordStore
{
    internal const string CreateRecordsTable = @"
CREATE TABLE IF NOT EXISTS oasis_records (
    id       BYTEA NOT NULL PRIMARY KEY,
    revision TEXT  NOT NULL,
    data     BYTEA NOT NULL
);";

    // PostgreSQL allows 1 GB in a field (https://www.postgresql.org/docs/current/limits.html); Core chunks above this
    // much lower figure so one record never costs that much memory.
    public const int MaxRecordStoreBytes = 64 * 1024 * 1024;

    private RecordStoreCapabilities _recordStoreCapabilities = new RecordStoreCapabilities();

    /// <summary>Weakest answers until activation has read what the server is actually set to.</summary>
    public RecordStoreCapabilities RecordStoreCapabilities => _recordStoreCapabilities;

    /// <summary>
    /// What may be claimed from the server's own settings. A setting the server does not report counts against it.
    /// Durability needs fsync, full_page_writes and a synchronous_commit that waits for the local flush
    /// (https://www.postgresql.org/docs/current/runtime-config-wal.html); reads are only current on a server that is
    /// not a standby (in_hot_standby, PostgreSQL 14 and later).
    /// </summary>
    public static RecordStoreCapabilities CapabilitiesFor(IReadOnlyDictionary<string, string> settings)
    {
        if (settings == null) throw new ArgumentNullException(nameof(settings));
        bool Is(string name, string value) => settings.TryGetValue(name, out var actual) && actual == value;
        var durable = Is("fsync", "on") && Is("full_page_writes", "on") &&
            settings.TryGetValue("synchronous_commit", out var commit) && commit is "on" or "local" or "remote_write" or "remote_apply";
        var primary = Is("in_hot_standby", "off");
        return new RecordStoreCapabilities
        {
            SurvivesRestart = durable,
            IsPrivate = true,
            // A database server reached over the network: every service sees the same data.
            IsShared = true,
            HasAtomicWrites = primary,
            HasLinearizableReads = primary,
            ListsAreImmediate = primary,
            MaxRecordBytes = MaxRecordStoreBytes
        };
    }

    private async Task InitialiseRecordStoreAsync(NpgsqlConnection connection)
    {
        await using (var create = new NpgsqlCommand(CreateRecordsTable, connection))
            await create.ExecuteNonQueryAsync().ConfigureAwait(false);
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var read = new NpgsqlCommand(
            "SELECT name, setting FROM pg_settings WHERE name IN ('fsync','full_page_writes','synchronous_commit','in_hot_standby')",
            connection);
        await using var rows = await read.ExecuteReaderAsync().ConfigureAwait(false);
        while (await rows.ReadAsync().ConfigureAwait(false)) settings[rows.GetString(0)] = rows.GetString(1);
        _recordStoreCapabilities = CapabilitiesFor(settings);
    }

    public async Task<StoredRecord> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        var key = Key(id);
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = new NpgsqlCommand("SELECT data, revision FROM oasis_records WHERE id=@id", connection);
        command.Parameters.AddWithValue("id", key);
        await using var row = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await row.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? new StoredRecord(id, row.GetFieldValue<byte[]>(0), row.GetString(1))
            : null;
    }

    public async Task<StoredRecordPage> ListIdsAsync(string prefix, string cursor, int pageSize, CancellationToken cancellationToken = default)
    {
        if (pageSize <= 0 || pageSize == int.MaxValue) throw new ArgumentOutOfRangeException(nameof(pageSize));
        var lower = Encoding.UTF8.GetBytes(prefix ?? string.Empty);
        var sql = new StringBuilder("SELECT id FROM oasis_records WHERE id >= @lower");
        if (lower.Length > 0) sql.Append(" AND id < @upper");
        if (cursor != null) sql.Append(" AND id > @cursor");
        sql.Append(" ORDER BY id LIMIT @limit");

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = new NpgsqlCommand(sql.ToString(), connection);
        command.Parameters.AddWithValue("lower", lower);
        if (lower.Length > 0) command.Parameters.AddWithValue("upper", PrefixUpperBound(lower));
        if (cursor != null) command.Parameters.AddWithValue("cursor", Encoding.UTF8.GetBytes(cursor));
        command.Parameters.AddWithValue("limit", pageSize + 1);

        var ids = new List<string>();
        await using (var rows = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
            while (await rows.ReadAsync(cancellationToken).ConfigureAwait(false))
                ids.Add(Encoding.UTF8.GetString(rows.GetFieldValue<byte[]>(0)));

        if (ids.Count <= pageSize) return new StoredRecordPage(ids, null);
        ids.RemoveAt(pageSize);
        return new StoredRecordPage(ids, ids[pageSize - 1]);
    }

    /// <summary>The first byte string after every string starting with the prefix. UTF-8 never contains 0xFF, so the
    /// last byte can always be raised.</summary>
    public static byte[] PrefixUpperBound(byte[] prefix)
    {
        if (prefix == null || prefix.Length == 0) throw new ArgumentException("A prefix is required.", nameof(prefix));
        var upper = (byte[])prefix.Clone();
        upper[^1]++;
        return upper;
    }

    public async Task<RecordWriteResult> CreateIfAbsentAsync(string id, byte[] data, CancellationToken cancellationToken = default)
    {
        var key = Key(id);
        if (data == null) throw new ArgumentNullException(nameof(data));
        var revision = NewRevision();
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = new NpgsqlCommand(
            "INSERT INTO oasis_records (id, revision, data) VALUES (@id, @revision, @data) ON CONFLICT (id) DO NOTHING", connection);
        command.Parameters.AddWithValue("id", key);
        command.Parameters.AddWithValue("revision", revision);
        command.Parameters.AddWithValue("data", data);
        try
        {
            return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1
                ? new RecordWriteResult(RecordWriteOutcome.Done, revision)
                : new RecordWriteResult(RecordWriteOutcome.Conflict);
        }
        catch (Exception cause) when (LeavesOutcomeUnknown(cause))
        {
            return new RecordWriteResult(RecordWriteOutcome.Unknown, error: cause.Message);
        }
    }

    public async Task<RecordWriteResult> ReplaceIfRevisionAsync(string id, string expectedRevision, byte[] data, CancellationToken cancellationToken = default)
    {
        if (data == null) throw new ArgumentNullException(nameof(data));
        var revision = NewRevision();
        return await ChangeIfRevisionAsync(
            "UPDATE oasis_records SET revision=@revision, data=@data WHERE id=@id AND revision=@expected",
            id, expectedRevision, revision,
            command =>
            {
                command.Parameters.AddWithValue("revision", revision);
                command.Parameters.AddWithValue("data", data);
            }, cancellationToken).ConfigureAwait(false);
    }

    public Task<RecordWriteResult> DeleteIfRevisionAsync(string id, string expectedRevision, CancellationToken cancellationToken = default) =>
        // A completed delete has no new revision; the one removed is returned, as Done requires one.
        ChangeIfRevisionAsync("DELETE FROM oasis_records WHERE id=@id AND revision=@expected",
            id, expectedRevision, expectedRevision, _ => { }, cancellationToken);

    private async Task<RecordWriteResult> ChangeIfRevisionAsync(string sql, string id, string expectedRevision, string doneRevision,
        Action<NpgsqlCommand> addParameters, CancellationToken cancellationToken)
    {
        var key = Key(id);
        if (string.IsNullOrEmpty(expectedRevision)) throw new ArgumentException("A revision is required.", nameof(expectedRevision));
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", key);
        command.Parameters.AddWithValue("expected", expectedRevision);
        addParameters(command);
        try
        {
            if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1)
                return new RecordWriteResult(RecordWriteOutcome.Done, doneRevision);
        }
        catch (Exception cause) when (LeavesOutcomeUnknown(cause))
        {
            return new RecordWriteResult(RecordWriteOutcome.Unknown, error: cause.Message);
        }
        // Nothing changed. Which of the two reasons applies is read afterwards.
        await using var exists = new NpgsqlCommand("SELECT 1 FROM oasis_records WHERE id=@id", connection);
        exists.Parameters.AddWithValue("id", key);
        return new RecordWriteResult(await exists.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) == null
            ? RecordWriteOutcome.NotFound
            : RecordWriteOutcome.Conflict);
    }

    /// <summary>
    /// Whether a write that failed may still have happened. An error the server sends back means the statement was
    /// rolled back, except where the connection or the server was being lost (classes 08 and 57, and 40003):
    /// https://www.postgresql.org/docs/current/errcodes-appendix.html. Those, and anything raised on our side of the
    /// wire while the statement ran, must be resolved by reading the record.
    /// </summary>
    public static bool LeavesOutcomeUnknown(Exception cause) => cause switch
    {
        PostgresException server => server.SqlState == "40003" ||
            server.SqlState.StartsWith("08", StringComparison.Ordinal) || server.SqlState.StartsWith("57", StringComparison.Ordinal),
        NpgsqlException => true,
        OperationCanceledException => true,
        TimeoutException => true,
        System.IO.IOException => true,
        _ => false
    };

    private static byte[] Key(string id)
    {
        if (string.IsNullOrEmpty(id)) throw new ArgumentException("A record id is required.", nameof(id));
        return Encoding.UTF8.GetBytes(id);
    }

    // Random, so a record deleted and created again can never match a revision read before the delete.
    private static string NewRevision() => Guid.NewGuid().ToString("N");
}
