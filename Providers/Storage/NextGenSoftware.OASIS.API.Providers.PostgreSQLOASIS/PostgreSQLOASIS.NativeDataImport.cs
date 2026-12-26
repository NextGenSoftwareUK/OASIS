using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using Npgsql;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS
{
    /// <summary>
    /// Native data import: reads another application's PostgreSQL tables from a caller-supplied connection, inside a
    /// read-only transaction. There is no configured demo store. See Docs/Devs/NATIVE_DATA_IMPORT.md.
    /// </summary>
    public partial class PostgreSQLOASIS : INativeDataImportProvider
    {
        private static readonly string[] NativeConnectionSettings = { "host", "port", "database", "username", "password", "schema", "tables", "sslMode" };

        public Core.Enums.ProviderType NativeDataProviderType => ProviderType.Value;

        public string DescribeNativeConnection(NativeConnection connection)
        {
            if (connection == null) return null!;
            var target = NativeTarget.Parse(connection);
            return $"postgresql://{target.Host.ToLowerInvariant()}:{target.Port}/{target.Database}/{target.Schema}";
        }

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                await using var lease = await NativeLease.OpenAsync(this, connection, cancellationToken).ConfigureAwait(false);
                var tables = await lease.TablesAsync(cancellationToken).ConfigureAwait(false);
                result.Result = tables.Where(table => table.HasPrimaryKey)
                    .Select(table => new NativeDataSource(table.Name, "table", table.EstimatedRows)).ToList();
                var unkeyed = tables.Count(table => !table.HasPrimaryKey);
                result.Message = $"{result.Result.Count} tables in schema '{lease.Target.Schema}'." +
                    (unkeyed == 0 ? "" : $" {unkeyed} without a primary key are not offered: their rows have no stable identity.");
            }
            catch (Exception cause) when (IsNativeFailure(cause))
            {
                NativeFailure(result, connection, cause, "Listing native PostgreSQL tables failed", "NATIVE_IMPORT_LIST_FAILED");
            }
            return result;
        }

        public async Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null!, CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<NativeRecordPage>();
            try
            {
                if (pageSize < 1) throw new ArgumentException("Page size must be at least 1.");
                await using var lease = await NativeLease.OpenAsync(this, connection, cancellationToken).ConfigureAwait(false);
                var table = (await lease.TablesAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(item => item.Name == sourceName)
                    ?? throw new ArgumentException($"'{sourceName}' is not an importable table in schema '{lease.Target.Schema}'.");
                if (!table.HasPrimaryKey)
                    throw new ArgumentException($"'{sourceName}' has no primary key, so its rows have no stable identity.");
                var columns = await lease.ColumnsAsync(table, cancellationToken).ConfigureAwait(false);
                var keys = columns.Where(column => column.KeyPosition > 0).OrderBy(column => column.KeyPosition).ToList();

                await using var command = lease.Command("");
                var after = "";
                if (continuationToken != null)
                {
                    var last = JsonSerializer.Deserialize<string[]>(continuationToken);
                    if (last == null || last.Length != keys.Count || last.Any(value => value == null))
                        throw new ArgumentException("The continuation token does not belong to this table.");
                    // Row comparison in primary-key order; each text value is cast back to its column type by the server.
                    after = $" WHERE ({string.Join(", ", keys.Select(key => "t." + Quote(key.Name)))}) > (" +
                        string.Join(", ", keys.Select((key, index) => $"CAST(@k{index} AS {key.Type})")) + ")";
                    for (var index = 0; index < keys.Count; index++) command.Parameters.AddWithValue("k" + index, last[index]);
                }
                command.CommandText =
                    $"SELECT {string.Join(", ", keys.Select(key => "t." + Quote(key.Name) + "::text"))}, {string.Join(", ", columns.Select(Projection))} " +
                    $"FROM {Quote(lease.Target.Schema)}.{Quote(table.Name)} AS t{after} " +
                    $"ORDER BY {string.Join(", ", keys.Select(key => "t." + Quote(key.Name)))} LIMIT @take";
                command.Parameters.AddWithValue("take", (long)pageSize + 1);

                var records = new List<NativeRecord>();
                string? lastKey = null;
                var more = false;
                await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                {
                    while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        if (records.Count == pageSize) { more = true; break; }
                        lastKey = ReadNativeKey(reader, keys.Count);
                        var fields = new Dictionary<string, object>(StringComparer.Ordinal);
                        for (var index = 0; index < columns.Count; index++)
                        {
                            var ordinal = keys.Count + index;
                            fields[columns[index].Name] = reader.IsDBNull(ordinal) ? null! : ToScalar(columns[index], reader.GetValue(ordinal));
                        }
                        records.Add(new NativeRecord(table.Name, lastKey, fields));
                    }
                }
                result.Result = new NativeRecordPage(records, more ? lastKey! : null!);
            }
            catch (Exception cause) when (IsNativeFailure(cause))
            {
                NativeFailure(result, connection, cause, $"Reading native PostgreSQL table '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        private static string ReadNativeKey(NpgsqlDataReader reader, int keyCount) =>
            JsonSerializer.Serialize(Enumerable.Range(0, keyCount).Select(reader.GetString).ToArray());

        private static bool IsNativeFailure(Exception cause) =>
            cause is NpgsqlException or InvalidOperationException or ArgumentException or FormatException or JsonException or TimeoutException;

        private static void NativeFailure<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
        {
            var message = connection?.Redact(cause.Message, "password") ?? cause.Message;
            var refused = cause is NativeConnectionRefusedException;
            // The exception object is not attached: a driver error may carry connection details.
            OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
            result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
        }

        private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";

        private static readonly string[] TypedColumns =
            { "boolean", "smallint", "integer", "bigint", "real", "double precision", "uuid", "bytea" };

        private static bool IsTimestamp(string type) => type.StartsWith("timestamp", StringComparison.Ordinal) && !type.EndsWith("]", StringComparison.Ordinal);

        /// <summary>Types Npgsql maps to a supported scalar are read as they are; everything else (arrays, JSON, ranges, custom types) as text.</summary>
        private static string Projection(NativeColumn column) =>
            TypedColumns.Contains(column.Type) || IsTimestamp(column.Type) ? Quote(column.Name) : Quote(column.Name) + "::text";

        private static object ToScalar(NativeColumn column, object value) => value switch
        {
            short small => (int)small,
            float single => float.IsFinite(single) ? (double)single : single.ToString(CultureInfo.InvariantCulture),
            double number => double.IsFinite(number) ? number : number.ToString(CultureInfo.InvariantCulture),
            byte[] bytes => Convert.ToBase64String(bytes),
            // numeric is read as text: values outside decimal's range (and NaN) stay text instead of failing the page.
            string text when column.Type.StartsWith("numeric", StringComparison.Ordinal) && !column.Type.EndsWith("]", StringComparison.Ordinal)
                && decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var exact) => exact,
            _ => value
        };

        private sealed record NativeTable(string Name, bool HasPrimaryKey, long? EstimatedRows);
        private sealed record NativeColumn(string Name, string Type, int KeyPosition, bool NotNull);

        private sealed record NativeTarget(string Host, int Port, string Database, string Schema, string[]? Tables)
        {
            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                var host = connection.Require("host").Trim();
                // A single host name or address only: Npgsql reads commas as a host list and a leading slash as a Unix socket.
                if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
                    throw new NativeConnectionRefusedException("'host' must be one host name or IP address.");
                var port = 5432;
                var portText = connection.Optional("port");
                if (portText != null && (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535))
                    throw new NativeConnectionRefusedException("'port' must be a number from 1 to 65535.");
                var tables = connection.Optional("tables")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var schema = connection.Optional("schema") ?? "public";
                if (schema.StartsWith("pg_", StringComparison.OrdinalIgnoreCase) || schema.Equals("information_schema", StringComparison.OrdinalIgnoreCase))
                    throw new NativeConnectionRefusedException("System schemas cannot be imported.");
                return new NativeTarget(host, port, connection.Require("database"), schema, tables);
            }
        }

        /// <summary>Lets a PostgreSQL-family provider adjust the data source a native import connects with (Nile turns type loading off).</summary>
        protected virtual void ConfigureNativeDataSource(NpgsqlDataSourceBuilder builder) { }

        private sealed class NativeLease : IAsyncDisposable
        {
            private readonly NpgsqlConnection _connection;
            private readonly NpgsqlTransaction _transaction;
            private readonly NpgsqlDataSource _dataSource;
            public NativeTarget Target { get; }

            private NativeLease(NpgsqlConnection connection, NpgsqlTransaction transaction, NativeTarget target,
                NpgsqlDataSource dataSource)
            {
                _connection = connection;
                _transaction = transaction;
                _dataSource = dataSource;
                Target = target;
            }

            public static async Task<NativeLease> OpenAsync(PostgreSQLOASIS reader, NativeConnection? supplied,
                CancellationToken cancellationToken)
            {
                if (supplied == null)
                    throw new NativeConnectionRefusedException("PostgreSQL native import has no configured store: send a connection.");
                var target = NativeTarget.Parse(supplied);
                var username = supplied.Require("username");
                var password = supplied.Require("password");
                var sslMode = (supplied.Optional("sslMode") ?? "require").ToLowerInvariant() switch
                {
                    "require" => SslMode.Require,
                    "verify-full" => SslMode.VerifyFull,
                    "disable" when NativeConnectionGuard.AllowPrivate => SslMode.Disable,
                    _ => throw new NativeConnectionRefusedException("'sslMode' must be 'require' or 'verify-full'.")
                };
                // The host is resolved once, through the guard, and Npgsql connects to that address; the name is used only for
                // TLS (SNI and the certificate check), so it is never looked up again after the check.
                var address = await NativeConnectionGuard.ResolvePinnedAddressAsync(target.Host, cancellationToken).ConfigureAwait(false);

                var settings = new NpgsqlConnectionStringBuilder
                {
                    Host = address.ToString(), Port = target.Port, Database = target.Database, Username = username, Password = password,
                    SslMode = sslMode, Pooling = false,
                    Timeout = (int)Math.Ceiling(NativeImportOptions.ConnectTimeout.TotalSeconds),
                    CommandTimeout = (int)Math.Ceiling(NativeImportOptions.ReadTimeout.TotalSeconds)
                };
                var builder = new NpgsqlDataSourceBuilder(settings.ConnectionString);
                builder.UseSslClientAuthenticationOptionsCallback(options => options.TargetHost = target.Host);
                reader.ConfigureNativeDataSource(builder);
                var dataSource = builder.Build();
                var connection = dataSource.CreateConnection();
                try
                {
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken).ConfigureAwait(false);
                    var lease = new NativeLease(connection, transaction, target, dataSource);
                    // Fixed text formats keep keys identical from one import to the next, whatever the server's defaults are.
                    await using var session = lease.Command(
                        "SET TRANSACTION READ ONLY; SET LOCAL TimeZone = 'UTC'; SET LOCAL DateStyle = 'ISO'; SET LOCAL IntervalStyle = 'iso_8601'; " +
                        "SET LOCAL bytea_output = 'hex'; SET LOCAL extra_float_digits = 1");
                    await session.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    return lease;
                }
                catch
                {
                    try { await connection.DisposeAsync().ConfigureAwait(false); }
                    finally { await dataSource.DisposeAsync().ConfigureAwait(false); }
                    throw;
                }
            }

            public NpgsqlCommand Command(string sql) => new NpgsqlCommand(sql, _connection, _transaction);

            /// <summary>Ordinary and partitioned tables of the schema, without OASIS's own "oasis_" tables.</summary>
            public async Task<IReadOnlyList<NativeTable>> TablesAsync(CancellationToken cancellationToken)
            {
                await using var command = Command(
                    "SELECT c.relname::text, EXISTS(SELECT 1 FROM pg_index i WHERE i.indrelid = c.oid AND i.indisprimary), c.reltuples::double precision " +
                    "FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace " +
                    "WHERE n.nspname = @schema AND c.relkind IN ('r','p') AND c.relispartition IS NOT TRUE " +
                    "AND c.relname NOT LIKE 'oasis\\_%' AND has_table_privilege(c.oid, 'SELECT') ORDER BY c.relname");
                command.Parameters.AddWithValue("schema", Target.Schema);
                var tables = new List<NativeTable>();
                await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var name = reader.GetString(0);
                    if (Target.Tables != null && !Target.Tables.Contains(name, StringComparer.Ordinal)) continue;
                    var estimate = reader.IsDBNull(2) ? -1 : reader.GetDouble(2);
                    // reltuples is -1 until the table has been analysed, and CockroachDB leaves it empty.
                    tables.Add(new NativeTable(name, reader.GetBoolean(1), estimate < 0 ? null : (long)estimate));
                }
                return tables;
            }

            public async Task<IReadOnlyList<NativeColumn>> ColumnsAsync(NativeTable table, CancellationToken cancellationToken)
            {
                await using var command = Command(
                    "SELECT a.attname::text, format_type(a.atttypid, a.atttypmod), COALESCE(CASE WHEN (array_position(i.indkey::int2[], a.attnum) - array_lower(i.indkey::int2[], 1) + 1) <= i.indnkeyatts THEN (array_position(i.indkey::int2[], a.attnum) - array_lower(i.indkey::int2[], 1) + 1) END, 0), a.attnotnull " +
                    "FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace " +
                    "LEFT JOIN pg_index i ON i.indrelid = c.oid AND i.indisprimary " +
                    "WHERE n.nspname = @schema AND c.relname = @table AND a.attnum > 0 AND NOT a.attisdropped ORDER BY a.attnum");
                command.Parameters.AddWithValue("schema", Target.Schema);
                command.Parameters.AddWithValue("table", table.Name);
                var columns = new List<NativeColumn>();
                await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    columns.Add(new NativeColumn(reader.GetString(0), reader.GetString(1), reader.GetInt32(2), reader.GetBoolean(3)));
                return columns;
            }

            public async ValueTask DisposeAsync()
            {
                try { await _transaction.DisposeAsync().ConfigureAwait(false); }
                finally
                {
                    try { await _connection.DisposeAsync().ConfigureAwait(false); }
                    finally { await _dataSource.DisposeAsync().ConfigureAwait(false); }
                }
            }
        }
    }
}
