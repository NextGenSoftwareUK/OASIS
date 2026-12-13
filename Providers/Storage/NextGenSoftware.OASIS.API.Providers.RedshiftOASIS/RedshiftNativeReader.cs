#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;
using Npgsql;
using NpgsqlTypes;

namespace NextGenSoftware.OASIS.API.Providers.RedshiftOASIS;

/// <summary>Reads explicitly selected Redshift application tables and the existing COPY-file profile.</summary>
public sealed class RedshiftNativeReader : INativeDataQueryProvider
{
    private const int ManagedPageLimit = 100;
    private const int ManagedColumnLimit = 128;
    private const int ManagedPageByteLimit = 4 * 1024 * 1024;
    private static readonly Regex Identifier = new(@"^[a-z_][a-z0-9_]{0,126}$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly HashSet<string> ScalarTypes = new(StringComparer.Ordinal)
    {
        "smallint", "integer", "bigint", "real", "double precision", "numeric", "decimal", "boolean", "date",
        "timestamp without time zone", "timestamp with time zone", "character", "character varying", "text"
    };
    private readonly RedshiftCopyFileReader copyReader = new();

    public ProviderType NativeDataProviderType => ProviderType.RedshiftOASIS;
    public string DescribeNativeConnection(NativeConnection connection) => UsesWarehouse(connection)
        ? WarehouseTable.Parse(connection).Identity
        : copyReader.DescribeNativeConnection(connection);
    public string DescribeVirtualQueryConnection(NativeConnection connection) => DescribeNativeConnection(connection);

    public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        if (!UsesWarehouse(connection))
            return await copyReader.ListNativeDataSourcesAsync(connection, cancellationToken).ConfigureAwait(false);
        try
        {
            var target = WarehouseTable.Parse(connection!);
            using var deadline = Deadline(cancellationToken);
            await using var session = await OpenAsync(target, deadline.Token).ConfigureAwait(false);
            await ReadColumnsAsync(session, target, deadline.Token).ConfigureAwait(false);
            return new OASISResult<IReadOnlyList<NativeDataSource>>(
                [new NativeDataSource(target.Table, "Redshift base table", null)]) { IsLoaded = true };
        }
        catch (Exception cause) when (IsManagedFailure(cause, cancellationToken))
        {
            return Fail<IReadOnlyList<NativeDataSource>>(cause, "NATIVE_IMPORT_LIST_FAILED");
        }
    }

    public async Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        if (!UsesWarehouse(connection))
            return await copyReader.ReadNativeRecordsAsync(sourceName, continuationToken, pageSize, connection, cancellationToken)
                .ConfigureAwait(false);
        try
        {
            var target = WarehouseTable.Parse(connection!);
            if (sourceName != target.Table || pageSize is < 1 or > 1000)
                throw new NativeConnectionRefusedException("Select the configured Redshift table and a page size from one to 1000.");
            var limit = Math.Min(pageSize, ManagedPageLimit);
            var scope = NativeJsonFile.Scope(target.Identity + "/" + target.Key, []);
            var previous = ReadCursor(continuationToken, scope);
            using var deadline = Deadline(cancellationToken);
            await using var session = await OpenAsync(target, deadline.Token).ConfigureAwait(false);
            var columns = await ReadColumnsAsync(session, target, deadline.Token).ConfigureAwait(false);
            var key = Quote(target.Key);
            var projection = string.Join(", ", columns.Select(c => c.AsText
                ? $"CAST({Quote(c.Name)} AS VARCHAR(64)) AS {Quote(c.Name)}" : Quote(c.Name)));
            await using var command = session.CreateCommand();
            command.CommandText = $"SELECT {projection} FROM {Quote(target.Schema)}.{Quote(target.Table)}"
                + (previous.HasValue ? $" WHERE {key} > $1" : string.Empty)
                + $" ORDER BY {key} ASC NULLS FIRST LIMIT {limit + 1}";
            if (previous.HasValue)
                command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Bigint, Value = previous.Value });

            await using var rows = await command.ExecuteReaderAsync(deadline.Token).ConfigureAwait(false);
            var keyOrdinal = rows.GetOrdinal(target.Key);
            var records = new List<NativeRecord>(limit);
            var remainingBytes = ManagedPageByteLimit;
            while (await rows.ReadAsync(deadline.Token).ConfigureAwait(false))
            {
                var actual = rows.GetValue(keyOrdinal) switch
                {
                    short s => s,
                    int i => i,
                    long l => l,
                    _ => throw new InvalidDataException("The Redshift key must be a non-null signed integer.")
                };
                if (previous.HasValue && actual <= previous.Value)
                    throw new InvalidDataException("The Redshift key must be unique across the selected rows.");
                if (records.Count == limit)
                    return new OASISResult<NativeRecordPage>(new NativeRecordPage(records,
                        FormattableString.Invariant($"{scope}:{previous}"))) { IsLoaded = true };

                var fields = new Dictionary<string, object>(StringComparer.Ordinal);
                for (var i = 0; i < columns.Count; i++)
                {
                    var value = rows.GetValue(i);
                    remainingBytes -= Encoding.UTF8.GetByteCount(columns[i].Name) +
                        (value is string text ? Encoding.UTF8.GetByteCount(text) : 64);
                    if (remainingBytes < 0)
                        throw new InvalidDataException("The Redshift page exceeded its byte limit.");
                    fields.Add(columns[i].Name, value is DBNull ? null! : value);
                }
                records.Add(new NativeRecord(sourceName, FormattableString.Invariant($"[{actual}]"), fields));
                previous = actual;
            }
            return new OASISResult<NativeRecordPage>(new NativeRecordPage(records, null!)) { IsLoaded = true };
        }
        catch (Exception cause) when (IsManagedFailure(cause, cancellationToken))
        {
            return Fail<NativeRecordPage>(cause, "NATIVE_IMPORT_READ_FAILED");
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) => QueryNativeRecordsAsync(
            sourceName, [new KeyValuePair<string, object>(matchField, matchValue)], fields, limit, connection, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
        IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        try
        {
            return QueryNativePredicateRecordsAsync(sourceName, NativeRecordFilter.CaptureEqualities(matches), fields,
                limit, connection, cancellationToken);
        }
        catch (ArgumentException cause)
        {
            return Task.FromResult(Fail<IReadOnlyList<NativeRecord>>(cause, "NATIVE_QUERY_INVALID"));
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) => UsesWarehouse(connection)
        ? NativeScanQuery.RunAsync(this, sourceName, filters, fields, limit, connection, cancellationToken)
        : copyReader.QueryNativePredicateRecordsAsync(sourceName, filters, fields, limit, connection, cancellationToken);

    private static bool UsesWarehouse(NativeConnection? connection) =>
        connection?.ContainsKey("host") == true || connection?.ContainsKey("database") == true;

    private static CancellationTokenSource Deadline(CancellationToken stop)
    {
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop);
        deadline.CancelAfter(NativeImportOptions.ReadTimeout);
        return deadline;
    }

    private static async Task<NpgsqlConnection> OpenAsync(WarehouseTable target, CancellationToken token)
    {
        await NativeConnectionGuard.EnsurePublicHostAsync(target.Host, token).ConfigureAwait(false);
        var session = new NpgsqlConnection(target.ConnectionString);
        try
        {
            await session.OpenAsync(token).ConfigureAwait(false);
            return session;
        }
        catch
        {
            await session.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task<IReadOnlyList<WarehouseColumn>> ReadColumnsAsync(NpgsqlConnection session,
        WarehouseTable target, CancellationToken token)
    {
        await using var command = session.CreateCommand();
        command.CommandText = "SELECT c.column_name, c.data_type, c.numeric_precision "
            + "FROM information_schema.columns c JOIN information_schema.tables t "
            + "ON t.table_schema = c.table_schema AND t.table_name = c.table_name "
            + "WHERE t.table_type = 'BASE TABLE' AND c.table_schema = $1 AND c.table_name = $2 ORDER BY c.ordinal_position";
        command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = target.Schema });
        command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = target.Table });
        await using var rows = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        var columns = new List<WarehouseColumn>();
        var hasIntegerKey = false;
        while (await rows.ReadAsync(token).ConfigureAwait(false))
        {
            var name = rows.GetString(0);
            var type = rows.GetString(1);
            if (columns.Count == ManagedColumnLimit || !ScalarTypes.Contains(type))
                throw new NativeConnectionRefusedException("Select a base table with no more than 128 supported scalar columns.");
            var asText = (type is "numeric" or "decimal") &&
                (rows.IsDBNull(2) || Convert.ToInt32(rows.GetValue(2), CultureInfo.InvariantCulture) > 28);
            columns.Add(new WarehouseColumn(name, asText));
            if (name == target.Key)
                hasIntegerKey = type is "smallint" or "integer" or "bigint";
        }
        if (!hasIntegerKey)
            throw new NativeConnectionRefusedException("Select a readable base table keyed by a signed integer column.");
        return columns;
    }

    private static long? ReadCursor(string? cursor, string scope)
    {
        if (cursor is null)
            return null;
        if (cursor.Length > 86 || !cursor.StartsWith(scope + ":", StringComparison.Ordinal) ||
            !long.TryParse(cursor.AsSpan(scope.Length + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
            throw new NativeConnectionRefusedException("The cursor belongs to a different Redshift table selection.");
        return value;
    }

    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private static bool IsManagedFailure(Exception cause, CancellationToken caller) =>
        cause is NpgsqlException or ArgumentException or InvalidOperationException or IOException or TimeoutException or OverflowException
        || cause is OperationCanceledException && !caller.IsCancellationRequested;

    private static OASISResult<T> Fail<T>(Exception cause, string code) => new()
    {
        IsError = true, ErrorCount = 1,
        ErrorCode = cause is NativeConnectionRefusedException ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code,
        Message = cause is NativeConnectionRefusedException or InvalidDataException ? cause.Message : "Redshift could not complete the read."
    };

    private sealed record WarehouseColumn(string Name, bool AsText);

    private sealed record WarehouseTable(string Host, string Schema, string Table, string Key, string Identity, string ConnectionString)
    {
        internal static WarehouseTable Parse(NativeConnection connection)
        {
            connection.RequireOnly("host", "port", "database", "username", "password", "schema", "table", "keyColumn");
            var host = connection.Require("host").ToLowerInvariant();
            if (Uri.CheckHostName(host) != UriHostNameType.Dns || host.Length > 253 ||
                !(host.EndsWith(".redshift.amazonaws.com", StringComparison.Ordinal) ||
                  host.EndsWith(".redshift-serverless.amazonaws.com", StringComparison.Ordinal) ||
                  host.EndsWith(".redshift.amazonaws.com.cn", StringComparison.Ordinal) ||
                  host.EndsWith(".redshift-serverless.amazonaws.com.cn", StringComparison.Ordinal)))
                throw new NativeConnectionRefusedException("Provide the AWS DNS hostname of the Redshift cluster or workgroup.");
            if (!int.TryParse(connection.Optional("port") ?? "5439", NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
                throw new NativeConnectionRefusedException("Provide a valid Redshift port.");

            var database = connection.Require("database");
            var schema = connection.Optional("schema") ?? "public";
            var table = connection.Require("table");
            var key = connection.Require("keyColumn");
            if (!Identifier.IsMatch(database) || !Identifier.IsMatch(schema) || !Identifier.IsMatch(table) || !Identifier.IsMatch(key) ||
                schema is "pg_catalog" or "information_schema" || table.StartsWith("oasis_", StringComparison.Ordinal))
                throw new NativeConnectionRefusedException("Select a named application table and key with lowercase Redshift identifiers.");

            var identity = FormattableString.Invariant($"redshift://{host}:{port}/{database}/{schema}/{table}");
            var settings = new NpgsqlConnectionStringBuilder
            {
                Host = host, Port = port, Database = database, Username = connection.Require("username"),
                Password = connection.Require("password"), SslMode = SslMode.VerifyFull,
                ServerCompatibilityMode = ServerCompatibilityMode.NoTypeLoading, Pooling = false, Enlist = false,
                Timeout = 10, CommandTimeout = 15
            };
            return new WarehouseTable(host, schema, table, key, identity, settings.ConnectionString);
        }
    }
}
