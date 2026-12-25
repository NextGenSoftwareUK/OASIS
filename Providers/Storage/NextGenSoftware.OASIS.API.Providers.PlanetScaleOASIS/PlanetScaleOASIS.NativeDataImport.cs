#nullable enable
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MySqlConnector;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.PlanetScaleOASIS
{
    /// <summary>
    /// Native data import over the MySQL protocol (MySQL, MariaDB, PlanetScale): reads another application's tables from a
    /// caller-supplied connection inside a read-only session. There is no configured demo store.
    /// </summary>
    public partial class PlanetScaleOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private static readonly string[] NativeConnectionSettings = { "host", "port", "database", "username", "password", "tables", "sslMode" };
        private static readonly string[] NativeSystemDatabases = { "mysql", "information_schema", "performance_schema", "sys" };

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.PlanetScaleOASIS;

        public string DescribeNativeConnection(NativeConnection connection)
        {
            if (connection == null) return null!;
            var target = NativeTarget.Parse(connection);
            return $"mysql://{target.Host.ToLowerInvariant()}:{target.Port}/{target.Database}";
        }

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                await using var mysql = await OpenNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                var tables = await NativeTablesAsync(mysql, target, cancellationToken).ConfigureAwait(false);
                result.Result = tables.Where(table => table.Keys.Count > 0)
                    .Select(table => new NativeDataSource(table.Name, "table", table.EstimatedRows)).ToList();
                var unkeyed = tables.Count(table => table.Keys.Count == 0);
                result.Message = $"{result.Result.Count} tables in database '{target.Database}'." +
                    (unkeyed == 0 ? "" : $" {unkeyed} without a primary key are not offered: their rows have no stable identity.");
            }
            catch (Exception cause) when (IsNativeFailure(cause))
            {
                NativeFailure(result, connection, cause, "Listing native MySQL tables failed", "NATIVE_IMPORT_LIST_FAILED");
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
                var target = NativeTarget.Require(connection);
                await using var mysql = await OpenNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                var table = (await NativeTablesAsync(mysql, target, cancellationToken).ConfigureAwait(false))
                    .FirstOrDefault(item => item.Name == sourceName)
                    ?? throw new ArgumentException($"'{sourceName}' is not an importable table of database '{target.Database}'.");
                var keys = table.Keys;
                if (keys.Count == 0) throw new ArgumentException($"'{sourceName}' has no primary key, so its rows have no stable identity.");
                var limit = Math.Min(pageSize, MaximumNativePage);

                await using var command = NativeCommand(mysql, "");
                var after = "";
                if (continuationToken != null)
                {
                    var last = JsonSerializer.Deserialize<string[]>(continuationToken);
                    if (last == null || last.Length != keys.Count || last.Any(value => value == null))
                        throw new ArgumentException("The continuation token does not belong to this table.");
                    after = $" WHERE ({string.Join(", ", keys.Select(key => Quote(key.Name)))}) > " +
                        $"({string.Join(", ", keys.Select((_, index) => "@k" + index))})";
                    // Bound as the column's own kind: comparing a number with text would round large integers.
                    for (var index = 0; index < keys.Count; index++)
                        command.Parameters.AddWithValue("@k" + index, KeyValue(keys[index].Type, last[index]));
                }
                command.CommandText = $"SELECT * FROM {Quote(table.Name)}{after} ORDER BY {string.Join(", ", keys.Select(key => Quote(key.Name)))} LIMIT @take";
                command.Parameters.AddWithValue("@take", limit + 1);

                var records = new List<NativeRecord>();
                var more = false;
                await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                {
                    while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        if (records.Count == limit) { more = true; break; }
                        var fields = new Dictionary<string, object>(StringComparer.Ordinal);
                        for (var index = 0; index < reader.FieldCount; index++)
                            fields[reader.GetName(index)] = reader.IsDBNull(index) ? null! : NativeValue(reader.GetValue(index));
                        var key = JsonSerializer.Serialize(keys.Select(column => KeyText(fields[column.Name])).ToArray());
                        records.Add(new NativeRecord(table.Name, key, fields));
                    }
                }
                result.Result = new NativeRecordPage(records, more ? records[^1].NativeKey : null!);
            }
            catch (Exception cause) when (IsNativeFailure(cause))
            {
                NativeFailure(result, connection, cause, $"Reading native MySQL table '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        private static string Quote(string identifier) => "`" + identifier.Replace("`", "``") + "`";

        private static bool IsBinaryType(string type) => type.EndsWith("binary", StringComparison.Ordinal) || type.EndsWith("blob", StringComparison.Ordinal);

        private static string KeyText(object value) => value switch
        {
            DateTime moment => moment.ToString("yyyy-MM-dd HH:mm:ss.ffffff", CultureInfo.InvariantCulture),
            bool flag => flag ? "1" : "0",
            _ => Convert.ToString(value, CultureInfo.InvariantCulture)!
        };

        private static object KeyValue(string type, string text) => type switch
        {
            "tinyint" or "smallint" or "mediumint" or "int" or "bigint" or "year" =>
                text.StartsWith('-') ? long.Parse(text, CultureInfo.InvariantCulture) : (object)ulong.Parse(text, CultureInfo.InvariantCulture),
            "decimal" => decimal.Parse(text, CultureInfo.InvariantCulture),
            _ when IsBinaryType(type) => Convert.FromBase64String(text),
            _ => text
        };

        private static object NativeValue(object value) => value switch
        {
            string or bool or int or long or double or decimal or Guid or DateTime => value,
            sbyte number => (int)number,
            byte number => (int)number,
            short number => (int)number,
            ushort number => (int)number,
            uint number => (long)number,
            ulong number => number <= long.MaxValue ? (long)number : (object)(decimal)number,
            float number => (double)number,
            byte[] bytes => Convert.ToBase64String(bytes),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture)!
        };

        private sealed record NativeKeyColumn(string Name, string Type);
        private sealed record NativeTable(string Name, IReadOnlyList<NativeKeyColumn> Keys, long? EstimatedRows);

        private static MySqlCommand NativeCommand(MySqlConnection connection, string text) =>
            new MySqlCommand(text, connection) { CommandTimeout = (int)Math.Ceiling(NativeImportOptions.ReadTimeout.TotalSeconds) };

        /// <summary>Base tables of the database with their primary keys, without OASIS's own oasis_ tables.</summary>
        private static async Task<IReadOnlyList<NativeTable>> NativeTablesAsync(MySqlConnection connection, NativeTarget target,
            CancellationToken cancellationToken)
        {
            var keys = new Dictionary<string, List<NativeKeyColumn>>(StringComparer.Ordinal);
            await using (var command = NativeCommand(connection,
                "SELECT k.TABLE_NAME, k.COLUMN_NAME, c.DATA_TYPE FROM information_schema.KEY_COLUMN_USAGE k " +
                "JOIN information_schema.COLUMNS c ON c.TABLE_SCHEMA = k.TABLE_SCHEMA AND c.TABLE_NAME = k.TABLE_NAME AND c.COLUMN_NAME = k.COLUMN_NAME " +
                "WHERE k.TABLE_SCHEMA = @database AND k.CONSTRAINT_NAME = 'PRIMARY' ORDER BY k.TABLE_NAME, k.ORDINAL_POSITION"))
            {
                command.Parameters.AddWithValue("@database", target.Database);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var name = reader.GetString(0);
                    if (!keys.TryGetValue(name, out var columns)) keys[name] = columns = new List<NativeKeyColumn>();
                    columns.Add(new NativeKeyColumn(reader.GetString(1), reader.GetString(2).ToLowerInvariant()));
                }
            }

            var tables = new List<NativeTable>();
            await using var list = NativeCommand(connection,
                "SELECT TABLE_NAME, TABLE_ROWS FROM information_schema.TABLES WHERE TABLE_SCHEMA = @database AND TABLE_TYPE = 'BASE TABLE' ORDER BY TABLE_NAME");
            list.Parameters.AddWithValue("@database", target.Database);
            await using var rows = await list.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await rows.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var name = rows.GetString(0);
                if (name.StartsWith("oasis_", StringComparison.OrdinalIgnoreCase)) continue;
                if (target.Tables != null && !target.Tables.Contains(name, StringComparer.Ordinal)) continue;
                tables.Add(new NativeTable(name, keys.TryGetValue(name, out var found) ? found : new List<NativeKeyColumn>(),
                    rows.IsDBNull(1) ? null : Convert.ToInt64(rows.GetValue(1), CultureInfo.InvariantCulture)));
            }
            return tables;
        }

        private static async Task<MySqlConnection> OpenNativeAsync(NativeTarget target, NativeConnection supplied,
            CancellationToken cancellationToken)
        {
            var username = supplied.Require("username");
            var password = supplied.Require("password");
            var mode = (supplied.Optional("sslMode") ?? "verify-full").ToLowerInvariant() switch
            {
                "verify-full" => MySqlSslMode.VerifyFull,
                "disable" when NativeConnectionGuard.AllowPrivate => MySqlSslMode.Disabled,
                _ => throw new NativeConnectionRefusedException("'sslMode' must be 'verify-full'.")
            };
            // The host is resolved once, through the guard, and the driver connects to that address. MySqlConnector cannot be
            // told a separate TLS name, so the certificate is checked here against the name the caller gave.
            var address = await NativeConnectionGuard.ResolvePinnedAddressAsync(target.Host, cancellationToken).ConfigureAwait(false);
            var settings = new MySqlConnectionStringBuilder
            {
                Server = address.ToString(), Port = (uint)target.Port, Database = target.Database, UserID = username, Password = password,
                SslMode = mode == MySqlSslMode.VerifyFull ? MySqlSslMode.Required : mode, Pooling = false,
                // The server must not be able to redirect the client elsewhere or ask it to send local files.
                ServerRedirectionMode = MySqlServerRedirectionMode.Disabled,
                AllowLoadLocalInfile = false,
                AllowPublicKeyRetrieval = mode == MySqlSslMode.Disabled,
                ConvertZeroDateTime = true,
                ConnectionTimeout = (uint)Math.Ceiling(NativeImportOptions.ConnectTimeout.TotalSeconds)
            };
            var connection = new MySqlConnection(settings.ConnectionString);
            if (mode == MySqlSslMode.VerifyFull) connection.RemoteCertificateValidationCallback = NativeConnectionGuard.CertificateNameCheck(target.Host);
            try
            {
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                await using var readOnly = NativeCommand(connection, "SET SESSION TRANSACTION READ ONLY");
                await readOnly.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                return connection;
            }
            catch
            {
                await connection.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        private static bool IsNativeFailure(Exception cause) =>
            cause is MySqlException or InvalidOperationException or ArgumentException or FormatException or JsonException
                or TimeoutException or OverflowException;

        private static void NativeFailure<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
        {
            var message = connection?.Redact(cause.Message, "password") ?? cause.Message;
            var refused = cause is NativeConnectionRefusedException;
            OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
            result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
        }

        private sealed record NativeTarget(string Host, int Port, string Database, string[]? Tables)
        {
            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("MySQL native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                var host = connection.Require("host").Trim();
                // One host only: MySqlConnector reads commas as a host list and a path as a Unix socket.
                if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
                    throw new NativeConnectionRefusedException("'host' must be one host name or IP address.");
                var port = 3306;
                var text = connection.Optional("port");
                if (text != null && (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535))
                    throw new NativeConnectionRefusedException("'port' must be a number from 1 to 65535.");
                var database = connection.Require("database");
                if (NativeSystemDatabases.Contains(database, StringComparer.OrdinalIgnoreCase))
                    throw new NativeConnectionRefusedException("System databases cannot be imported.");
                return new NativeTarget(host, port, database,
                    connection.Optional("tables")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }
    }
}
