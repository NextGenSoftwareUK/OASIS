using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

/// <summary>The oasis_records table on any PostgreSQL-wire server, reached through the connections given.</summary>
public sealed class PostgreSqlRecordTable : IOASISRecordStore
{
    private readonly Func<NpgsqlConnection> _connect;

    public PostgreSqlRecordTable(Func<NpgsqlConnection> connect) => _connect = connect ?? throw new ArgumentNullException(nameof(connect));

    /// <summary>Weakest answers until <see cref="InitialiseAsync"/> has read what the server is actually set to.</summary>
    public RecordStoreCapabilities Capabilities { get; private set; } = new RecordStoreCapabilities();

    RecordStoreCapabilities IOASISRecordStore.RecordStoreCapabilities => Capabilities;

    public async Task InitialiseAsync(NpgsqlConnection connection)
    {
        await using (var create = new NpgsqlCommand(PostgreSQLOASIS.CreateRecordsTable, connection))
            await create.ExecuteNonQueryAsync().ConfigureAwait(false);
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var read = new NpgsqlCommand(
            "SELECT name, setting FROM pg_settings WHERE name IN ('fsync','full_page_writes','synchronous_commit','in_hot_standby')",
            connection);
        await using var rows = await read.ExecuteReaderAsync().ConfigureAwait(false);
        while (await rows.ReadAsync().ConfigureAwait(false)) settings[rows.GetString(0)] = rows.GetString(1);
        Capabilities = PostgreSQLOASIS.CapabilitiesFor(settings);
    }

    public async Task<StoredRecord> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        var key = Key(id);
        await using var connection = _connect();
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

        await using var connection = _connect();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = new NpgsqlCommand(sql.ToString(), connection);
        command.Parameters.AddWithValue("lower", lower);
        if (lower.Length > 0) command.Parameters.AddWithValue("upper", PostgreSQLOASIS.PrefixUpperBound(lower));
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

    public async Task<RecordWriteResult> CreateIfAbsentAsync(string id, byte[] data, CancellationToken cancellationToken = default)
    {
        var key = Key(id);
        if (data == null) throw new ArgumentNullException(nameof(data));
        var revision = NewRevision();
        await using var connection = _connect();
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
        catch (Exception cause) when (PostgreSQLOASIS.LeavesOutcomeUnknown(cause))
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
        await using var connection = _connect();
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
        catch (Exception cause) when (PostgreSQLOASIS.LeavesOutcomeUnknown(cause))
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

    private static byte[] Key(string id)
    {
        if (string.IsNullOrEmpty(id)) throw new ArgumentException("A record id is required.", nameof(id));
        return Encoding.UTF8.GetBytes(id);
    }

    // Random, so a record deleted and created again can never match a revision read before the delete.
    private static string NewRevision() => Guid.NewGuid().ToString("N");
}
