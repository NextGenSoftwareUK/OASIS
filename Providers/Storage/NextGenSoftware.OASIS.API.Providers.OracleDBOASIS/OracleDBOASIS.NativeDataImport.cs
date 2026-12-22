#nullable enable
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using Oracle.ManagedDataAccess.Client;

namespace NextGenSoftware.OASIS.API.Providers.OracleDBOASIS
{
    /// <summary>
    /// Native data import from another application's Oracle schema with a caller-supplied connection. Each table that has a
    /// primary key of number, character, date or timestamp columns is a source and each row a record keyed by those values,
    /// paged in primary-key order. OASIS's own "OASIS_" tables are never read. Only queries are sent.
    /// </summary>
    public partial class OracleDBOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private static readonly string[] NativeConnectionSettings =
            { "host", "port", "serviceName", "username", "password", "schema", "tables", "protocol", "serverCertDn" };
        private static readonly Regex NativeHost = new Regex("^[A-Za-z0-9._-]{1,253}$", RegexOptions.CultureInvariant);
        // The expected subject of the server certificate, e.g. CN=db.example.com,O=Example,C=US: letters, digits and the DN separators only.
        private static readonly Regex NativeCertDn = new Regex("^[A-Za-z0-9=,._ -]{3,256}$", RegexOptions.CultureInvariant);
        private const string DateFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff";
        private const string OracleDateFormat = "YYYY-MM-DD\"T\"HH24:MI:SS.FF7";

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.OracleDBOASIS;

        public string DescribeNativeConnection(NativeConnection connection)
        {
            if (connection == null) return null!;
            var target = NativeTarget.Parse(connection);
            return $"oracle://{target.Host.ToLowerInvariant()}:{target.Port}/{target.Service}/{target.Schema}";
        }

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                await using var database = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                var tables = await NativeTablesAsync(database, target, cancellationToken).ConfigureAwait(false);
                result.Result = tables.Keys.OrderBy(name => name, StringComparer.Ordinal)
                    .Select(name => new NativeDataSource(name, "table", null)).ToList();
                result.Message = $"{result.Result.Count} keyed tables in schema {target.Schema}.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, "Listing Oracle tables failed", "NATIVE_IMPORT_LIST_FAILED");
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
                await using var database = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                var tables = await NativeTablesAsync(database, target, cancellationToken).ConfigureAwait(false);
                if (sourceName == null || !tables.TryGetValue(sourceName, out var keys))
                    throw new ArgumentException($"'{sourceName}' is not an importable table of this connection.");
                var limit = Math.Min(pageSize, MaximumNativePage);

                await using var command = database.CreateCommand();
                command.BindByName = true;
                command.CommandTimeout = (int)NativeImportOptions.ReadTimeout.TotalSeconds;
                var after = "";
                if (continuationToken != null)
                {
                    var last = JsonSerializer.Deserialize<string[]>(continuationToken)
                        ?? throw new ArgumentException("The continuation token is not valid.");
                    if (last.Length != keys.Count) throw new ArgumentException("The continuation token is not valid.");
                    var branches = new List<string>();
                    for (var index = 0; index < keys.Count; index++)
                    {
                        var terms = Enumerable.Range(0, index).Select(previous => $"{Quote(keys[previous].Name)} = {Bind(keys[previous], previous)}").ToList();
                        terms.Add($"{Quote(keys[index].Name)} > {Bind(keys[index], index)}");
                        branches.Add("(" + string.Join(" AND ", terms) + ")");
                        var parameter = command.Parameters.Add("k" + index, keys[index].IsNumber ? OracleDbType.Decimal : OracleDbType.Varchar2);
                        parameter.Value = keys[index].IsNumber ? decimal.Parse(last[index], CultureInfo.InvariantCulture) : (object)last[index];
                    }
                    after = " WHERE " + string.Join(" OR ", branches);
                }
                command.CommandText = $"SELECT * FROM {Quote(target.Schema)}.{Quote(sourceName)}{after} ORDER BY " +
                    string.Join(", ", keys.Select(key => Quote(key.Name))) + $" FETCH FIRST {limit + 1} ROWS ONLY";
                command.InitialLOBFetchSize = -1;

                var records = new List<NativeRecord>();
                var more = false;
                await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    if (records.Count == limit) { more = true; break; }
                    var fields = new Dictionary<string, object>(StringComparer.Ordinal);
                    for (var column = 0; column < reader.FieldCount; column++)
                        fields[reader.GetName(column)] = NativeValue(reader, column);
                    var identity = JsonSerializer.Serialize(keys.Select(key => KeyText(fields[key.Name])).ToArray());
                    records.Add(new NativeRecord(sourceName, identity, fields));
                }
                result.Result = new NativeRecordPage(records, more ? records[^1].NativeKey : null!);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, $"Reading Oracle table '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        private static string Quote(string name) => name.IndexOf('"') < 0
            ? "\"" + name + "\"" : throw new ArgumentException("Identifiers containing quotes cannot be queried.");

        private static string Bind(NativeKeyColumn key, int index) => key.IsNumber ? ":k" + index
            : key.IsTime ? $"TO_TIMESTAMP(:k{index}, '{OracleDateFormat}')" : ":k" + index;

        private static string KeyText(object value) => value switch
        {
            DateTime time => time.ToString(DateFormat, CultureInfo.InvariantCulture),
            IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString()!
        };

        private static object NativeValue(DbDataReader reader, int column)
        {
            if (reader.IsDBNull(column)) return null!;
            // Every NUMBER is read through OracleDecimal: the default CLR mapping can be a double and lose precision.
            if (((OracleDataReader)reader).GetProviderSpecificFieldType(column) == typeof(Oracle.ManagedDataAccess.Types.OracleDecimal))
            {
                var number = ((OracleDataReader)reader).GetOracleDecimal(column);
                var text = number.ToString();
                if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var whole)) return whole;
                return decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var exact) ? exact : text;
            }
            var value = reader.GetValue(column);
            return value switch
            {
                string or bool or DateTime or double or float or long or int or short => value,
                byte[] bytes => Convert.ToBase64String(bytes),
                _ => Convert.ToString(value, CultureInfo.InvariantCulture)!
            };
        }

        private static async Task<Dictionary<string, List<NativeKeyColumn>>> NativeTablesAsync(OracleConnection database,
            NativeTarget target, CancellationToken cancellationToken)
        {
            await using var command = database.CreateCommand();
            command.BindByName = true;
            command.CommandTimeout = (int)NativeImportOptions.ReadTimeout.TotalSeconds;
            command.CommandText =
                "SELECT c.table_name, col.column_name, t.data_type FROM all_constraints c " +
                "JOIN all_cons_columns col ON col.owner = c.owner AND col.constraint_name = c.constraint_name " +
                "JOIN all_tab_columns t ON t.owner = c.owner AND t.table_name = c.table_name AND t.column_name = col.column_name " +
                "WHERE c.constraint_type = 'P' AND c.owner = :owner ORDER BY c.table_name, col.position";
            command.Parameters.Add("owner", OracleDbType.Varchar2).Value = target.Schema;
            var tables = new Dictionary<string, List<NativeKeyColumn>>(StringComparer.Ordinal);
            var unsupported = new HashSet<string>(StringComparer.Ordinal);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var table = reader.GetString(0);
                var type = reader.GetString(2);
                if (!target.Allows(table)) continue;
                var key = new NativeKeyColumn(reader.GetString(1), type == "NUMBER",
                    type == "DATE" || type.StartsWith("TIMESTAMP", StringComparison.Ordinal) && !type.Contains("ZONE"));
                if (!key.IsNumber && !key.IsTime && type is not ("VARCHAR2" or "CHAR" or "NVARCHAR2" or "NCHAR")) unsupported.Add(table);
                if (!tables.TryGetValue(table, out var columns)) tables[table] = columns = new List<NativeKeyColumn>();
                columns.Add(key);
            }
            foreach (var table in unsupported) tables.Remove(table);
            return tables;
        }

        private static async Task<OracleConnection> ConnectNativeAsync(NativeTarget target, NativeConnection connection,
            CancellationToken cancellationToken)
        {
            // Resolve once and connect to that address, for tcp and tcps alike: the driver has no certificate callback, so a name
            // resolved a second time by the driver could lead somewhere the check did not see. Over tcps the certificate is
            // checked against the expected DN the caller gave (not against the address we connect to).
            string host = await PinnedHostAsync(target.Host, cancellationToken).ConfigureAwait(false);
            var settings = new OracleConnectionStringBuilder
            {
                DataSource = NativeDescriptor(target, host),
                UserID = connection.Require("username"),
                Password = connection.Require("password"),
                Pooling = false,
                ConnectionTimeout = (int)NativeImportOptions.ConnectTimeout.TotalSeconds
            };
            var database = new OracleConnection(settings.ConnectionString);
            try { await database.OpenAsync(cancellationToken).ConfigureAwait(false); }
            catch { await database.DisposeAsync().ConfigureAwait(false); throw; }
            return database;
        }

        /// <summary>The one address the connection is made to: the checked result of resolving <paramref name="host"/> once.</summary>
        internal static async Task<string> PinnedHostAsync(string host, CancellationToken cancellationToken) =>
            (await NativeConnectionGuard.ResolvePinnedAddressAsync(host, cancellationToken).ConfigureAwait(false)).ToString();

        /// <summary>The connect descriptor for <paramref name="host"/> (the address already checked and pinned). Over tcps it also names the DN the server certificate must carry.</summary>
        internal static string NativeDescriptor(string protocol, string host, int port, string service, string serverCertDn)
        {
            var address = host.Contains(':') ? $"[{host}]" : host;
            var security = protocol == "tcps" ? $"(SECURITY=(SSL_SERVER_DN_MATCH=TRUE)(SSL_SERVER_CERT_DN=\"{serverCertDn}\"))" : "";
            return $"(DESCRIPTION=(ADDRESS=(PROTOCOL={protocol})(HOST={address})(PORT={port}))(CONNECT_DATA=(SERVICE_NAME={service})){security})";
        }

        private static string NativeDescriptor(NativeTarget target, string host) =>
            NativeDescriptor(target.Protocol, host, target.Port, target.Service, target.ServerCertDn);

        private static bool IsNativeFailure(Exception cause, CancellationToken cancellationToken) =>
            cause is DbException or InvalidOperationException or ArgumentException or FormatException or OverflowException
                or JsonException or TimeoutException
            || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

        private static void NativeFailure<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
        {
            var message = connection?.Redact(cause.Message, "password") ?? cause.Message;
            var refused = cause is NativeConnectionRefusedException;
            // The exception object is not attached: a driver error may carry connection details.
            OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
            result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
        }

        private sealed record NativeKeyColumn(string Name, bool IsNumber, bool IsTime);

        private sealed record NativeTarget(string Host, int Port, string Service, string Protocol, string Schema, string[] Tables, string ServerCertDn)
        {
            public bool Allows(string table) => !table.StartsWith("OASIS_", StringComparison.OrdinalIgnoreCase)
                && !table.StartsWith("BIN$", StringComparison.Ordinal)
                && (Tables.Length == 0 || Tables.Contains(table, StringComparer.Ordinal));

            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("Oracle native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                var host = connection.Require("host").Trim();
                var service = connection.Require("serviceName").Trim();
                if (!NativeHost.IsMatch(host) || !NativeHost.IsMatch(service))
                    throw new NativeConnectionRefusedException("'host' and 'serviceName' must be plain names.");
                var protocol = (connection.Optional("protocol") ?? "tcps").ToLowerInvariant();
                if (!(protocol == "tcps" || protocol == "tcp" && NativeConnectionGuard.AllowPrivate))
                    throw new NativeConnectionRefusedException("'protocol' must be 'tcps': native import does not send credentials unencrypted.");
                var serverCertDn = connection.Optional("serverCertDn");
                if (protocol == "tcps")
                {
                    if (serverCertDn == null)
                        throw new NativeConnectionRefusedException("The connection needs 'serverCertDn' (the expected server certificate subject, for example CN=db.example.com): the connection is made to a checked address, so the certificate is checked against this name.");
                    if (!NativeCertDn.IsMatch(serverCertDn))
                        throw new NativeConnectionRefusedException("'serverCertDn' must be a certificate subject such as CN=db.example.com.");
                }
                var portText = connection.Optional("port");
                var port = 2484;
                if (portText != null && (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535))
                    throw new NativeConnectionRefusedException("'port' must be a number from 1 to 65535.");
                // Unquoted Oracle names are upper case; the account's own schema is the default.
                var schema = connection.Optional("schema") ?? connection.Require("username").ToUpperInvariant();
                return new NativeTarget(host, port, service, protocol, schema,
                    (connection.Optional("tables") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                    serverCertDn ?? "");
            }
        }
    }
}
