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

    private PostgreSqlRecordTable _records;
    private PostgreSqlRecordTable Records => _records ??= new PostgreSqlRecordTable(CreateConnection);

    public RecordStoreCapabilities RecordStoreCapabilities => Records.Capabilities;

    public Task<StoredRecord> GetAsync(string id, CancellationToken cancellationToken = default) => Records.GetAsync(id, cancellationToken);

    public Task<StoredRecordPage> ListIdsAsync(string prefix, string cursor, int pageSize, CancellationToken cancellationToken = default) =>
        Records.ListIdsAsync(prefix, cursor, pageSize, cancellationToken);

    public Task<RecordWriteResult> CreateIfAbsentAsync(string id, byte[] data, CancellationToken cancellationToken = default) =>
        Records.CreateIfAbsentAsync(id, data, cancellationToken);

    public Task<RecordWriteResult> ReplaceIfRevisionAsync(string id, string expectedRevision, byte[] data, CancellationToken cancellationToken = default) =>
        Records.ReplaceIfRevisionAsync(id, expectedRevision, data, cancellationToken);

    public Task<RecordWriteResult> DeleteIfRevisionAsync(string id, string expectedRevision, CancellationToken cancellationToken = default) =>
        Records.DeleteIfRevisionAsync(id, expectedRevision, cancellationToken);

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

    /// <summary>The first byte string after every string starting with the prefix. UTF-8 never contains 0xFF, so the
    /// last byte can always be raised.</summary>
    public static byte[] PrefixUpperBound(byte[] prefix)
    {
        if (prefix == null || prefix.Length == 0) throw new ArgumentException("A prefix is required.", nameof(prefix));
        var upper = (byte[])prefix.Clone();
        upper[^1]++;
        return upper;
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
}
