using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.SQLServerDBOASIS.UnitTests")]

namespace NextGenSoftware.OASIS.API.Providers.SQLServerDBOASIS
{
    /// <summary>
    /// Native data import and virtual holon reads over another application's SQL Server tables, from a caller-supplied
    /// <see cref="NativeConnection"/>. Only SELECT statements are issued (use a read-only login). Tables need a primary key,
    /// which is each record's native key for import and virtual reads alike. The OASIS tables are never read. Predicates
    /// run in the server before the ordered limit; text is compared ordinally, including trailing spaces.
    /// </summary>
    public partial class SQLServerDBOASIS : INativeDataQueryProvider
    {
        private const int MaximumNativeQueryBytes = 1024 * 1024;
        private const string Ordinal = "Latin1_General_100_BIN2";
        private static readonly string[] NativeConnectionSettings =
            { "host", "port", "database", "username", "password", "schema", "tables", "trustServerCertificate" };

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.SQLServerDBOASIS;

        public string DescribeNativeConnection(NativeConnection connection)
        {
            if (connection == null) return null!;
            var target = NativeTarget.Parse(connection);
            return $"sqlserver://{target.Host.ToLowerInvariant()}:{target.Port}/{target.Database}/{target.Schema}";
        }

        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("Virtual SQL Server reads need a named connection.")
                : DescribeNativeConnection(connection);

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                await using var open = await OpenNativeAsync(connection, cancellationToken).ConfigureAwait(false);
                var tables = await NativeTablesAsync(open, NativeTarget.Parse(connection), cancellationToken).ConfigureAwait(false);
                result.Result = tables.Where(table => table.HasPrimaryKey)
                    .Select(table => new NativeDataSource(table.Name, "table", table.Rows)).ToList();
                var unkeyed = tables.Count(table => !table.HasPrimaryKey);
                result.Message = $"{result.Result.Count} SQL Server tables." +
                    (unkeyed == 0 ? "" : $" {unkeyed} without a primary key are not offered: their rows have no stable identity.");
            }
            catch (Exception cause) when (IsNativeFailure(cause))
            {
                NativeFailure(result, cause, "Listing native SQL Server tables failed.", "NATIVE_IMPORT_LIST_FAILED");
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
                await using var open = await OpenNativeAsync(connection, cancellationToken).ConfigureAwait(false);
                var target = NativeTarget.Parse(connection);
                var (table, columns) = await NativeTableAsync(open, target, sourceName, cancellationToken).ConfigureAwait(false);
                var keys = Keys(columns);
                await using var command = NativeCommand(open);

                var after = "";
                if (continuationToken != null)
                {
                    var last = JsonSerializer.Deserialize<string[]>(continuationToken);
                    if (last == null || last.Length != keys.Count || last.Any(value => value == null))
                        throw new ArgumentException("The continuation token does not belong to this table.");
                    for (var index = 0; index < keys.Count; index++)
                        command.Parameters.Add(new SqlParameter("@k" + index, SqlDbType.NVarChar, -1) { Value = last[index] });
                    // SQL Server has no row comparison: the composite "greater than" is spelled out.
                    string Typed(int index) => $"CONVERT({keys[index].Declaration}, @k{index}{KeyStyle(keys[index])})";
                    after = " WHERE " + string.Join(" OR ", Enumerable.Range(0, keys.Count).Select(position => "(" + string.Join(" AND ",
                        Enumerable.Range(0, position).Select(i => $"t.{Bracket(keys[i].Name)} = {Typed(i)}")
                            .Append($"t.{Bracket(keys[position].Name)} > {Typed(position)}")) + ")"));
                }

                command.CommandText = $"SELECT TOP (@take) {string.Join(", ", keys.Select(KeyText).Concat(columns.Select(Projection)))} " +
                    $"FROM {Bracket(target.Schema)}.{Bracket(table.Name)} AS t{after} ORDER BY {string.Join(", ", keys.Select(key => "t." + Bracket(key.Name)))}";
                command.Parameters.Add(new SqlParameter("@take", SqlDbType.BigInt) { Value = (long)pageSize + 1 });

                var records = new List<NativeRecord>();
                var more = false;
                await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                {
                    while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        if (records.Count == pageSize) { more = true; break; }
                        records.Add(ReadNativeRow(reader, table.Name, keys.Count, columns));
                    }
                }
                result.Result = new NativeRecordPage(records, more ? records[^1].NativeKey : null!);
            }
            catch (Exception cause) when (IsNativeFailure(cause))
            {
                NativeFailure(result, cause, $"Reading native SQL Server table '{sourceName}' failed.", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(
            string sourceName, string matchField, object matchValue, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            QueryNativeRecordsAsync(sourceName, new[] { new KeyValuePair<string, object>(matchField, matchValue) },
                fields, limit, connection, cancellationToken);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(
            string sourceName, IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null!, CancellationToken cancellationToken = default)
        {
            try
            {
                return QueryNativePredicateRecordsAsync(sourceName, NativeRecordFilter.CaptureEqualities(matches),
                    fields, limit, connection, cancellationToken);
            }
            catch (ArgumentException)
            {
                return Task.FromResult(NativeQueryError("NATIVE_QUERY_INVALID", "One to eight typed scalar matches are required."));
            }
        }

        public async Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(
            string sourceName, IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null!, CancellationToken cancellationToken = default)
        {
            if (connection == null || string.IsNullOrWhiteSpace(sourceName) || filters == null || filters.Count is < 1 or > 8 ||
                filters.Any(filter => filter == null) || fields == null || fields.Count is < 1 or > 32 ||
                fields.Any(string.IsNullOrWhiteSpace) || fields.Distinct(StringComparer.Ordinal).Count() != fields.Count ||
                limit is < 1 or > 100)
                return NativeQueryError("NATIVE_QUERY_INVALID", "Select a table, one to eight typed matches, fields and a row limit.");
            filters = NativeRecordFilter.Capture(filters);
            fields = fields.ToArray();
            // CHARINDEX, LEFT and RIGHT compare at most 4000 characters; a longer text match would be silently truncated.
            if (filters.Any(filter => filter.Function != NativeRecordFunction.None && filter.Value is string { Length: > 4000 }))
                return NativeQueryError("NATIVE_QUERY_INVALID", "SQL Server text matches take at most 4000 characters.");

            try
            {
                await using var open = await OpenNativeAsync(connection, cancellationToken).ConfigureAwait(false);
                var target = NativeTarget.Parse(connection);
                var (table, columns) = await NativeTableAsync(open, target, sourceName, cancellationToken).ConfigureAwait(false);
                var byName = columns.ToDictionary(column => column.Name, StringComparer.Ordinal);
                if (filters.Any(filter => !byName.ContainsKey(filter.Field)) || fields.Any(field => !byName.ContainsKey(field)))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "The filter and projection must select named table columns.");

                var keys = Keys(columns);
                var selected = fields.Select(field => byName[field]).ToList();
                await using var command = NativeCommand(open);
                command.CommandTimeout = Math.Max(1, Math.Min(30, (int)Math.Ceiling(NativeImportOptions.ReadTimeout.TotalSeconds)));
                var predicates = filters.Select((filter, index) => NativePredicate(byName[filter.Field], filter, index, command)).ToList();
                command.CommandText = $"SELECT TOP (@take) {string.Join(", ", keys.Select(KeyText).Concat(selected.Select(Projection)))} " +
                    $"FROM {Bracket(target.Schema)}.{Bracket(table.Name)} AS t WHERE {string.Join(" AND ", predicates)} " +
                    $"ORDER BY {string.Join(", ", keys.Select(key => "t." + Bracket(key.Name)))}";
                command.Parameters.Add(new SqlParameter("@take", SqlDbType.BigInt) { Value = (long)limit });

                var records = new List<NativeRecord>(limit);
                long remaining = MaximumNativeQueryBytes;
                await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var record = ReadNativeRow(reader, table.Name, keys.Count, selected);
                    remaining -= record.Fields.Values.Sum(value => value is string text ? Encoding.UTF8.GetByteCount(text) : (long)sizeof(long));
                    if (remaining < 0)
                        return NativeQueryError("NATIVE_QUERY_PAYLOAD_LIMIT", "The native SQL Server projection exceeds the virtual query byte limit.");
                    records.Add(record);
                }
                return new OASISResult<IReadOnlyList<NativeRecord>> { Result = records.AsReadOnly(), IsLoaded = true };
            }
            catch (NativeConnectionRefusedException cause)
            {
                return NativeQueryError("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
            }
            catch (Exception cause) when (IsNativeFailure(cause))
            {
                return NativeQueryError("NATIVE_QUERY_FAILED", "The native SQL Server query failed.");
            }
        }

        private static string NativePredicate(NativeColumn column, NativeRecordFilter filter, int index, SqlCommand command)
        {
            var name = "t." + Bracket(column.Name);
            var parameter = "@m" + index;
            var symbol = filter.Operator switch
            {
                CosmicQueryComparisonOperator.Equal => "=",
                CosmicQueryComparisonOperator.NotEqual => "<>",
                CosmicQueryComparisonOperator.GreaterThan => ">",
                CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
                CosmicQueryComparisonOperator.LessThan => "<",
                CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
                _ => throw new ArgumentException("Unknown native comparison.")
            };
            // char and nchar are blank padded, so they are not treated as the string they were written as.
            var isText = column.Type is "varchar" or "nvarchar" or "text" or "ntext";
            var text = $"CONVERT(nvarchar(max), {name})";
            var ordinal = $"{text} COLLATE {Ordinal}";
            void Add(SqlDbType type, object value, int size = 0) => command.Parameters.Add(new SqlParameter(parameter, type, size) { Value = value });
            // "=" ignores trailing spaces, so equal text must also be equally long.
            string Same(string left) => $"({left} = {parameter} AND DATALENGTH({left}) = DATALENGTH({parameter}))";

            if (filter.Function == NativeRecordFunction.Utf16Length)
            {
                if (!isText) return "1 = 0";
                Add(SqlDbType.BigInt, filter.Value);
                return $"DATALENGTH({text}) / 2 {symbol} {parameter}";
            }
            var negated = filter.Operator == CosmicQueryComparisonOperator.NotEqual;
            if (filter.Function != NativeRecordFunction.None)
            {
                var match = "1 = 0";
                if (isText)
                {
                    var literal = (string)filter.Value;
                    if (literal.Length == 0) match = $"{name} IS NOT NULL";
                    else
                    {
                        Add(SqlDbType.NVarChar, literal, 4000);
                        match = filter.Function switch
                        {
                            NativeRecordFunction.Contains => $"CHARINDEX({parameter}, {ordinal}) > 0",
                            NativeRecordFunction.StartsWith => Same($"LEFT({ordinal}, DATALENGTH({parameter}) / 2)"),
                            NativeRecordFunction.EndsWith => Same($"RIGHT({ordinal}, DATALENGTH({parameter}) / 2)"),
                            _ => throw new ArgumentException("Unsupported native predicate function.")
                        };
                    }
                }
                // A missing value does not match, so its negation is true.
                return negated ? $"({name} IS NULL OR NOT ({match}))" : $"({match})";
            }

            switch (filter.Value)
            {
                case string value:
                    if (!isText) return negated ? $"{name} IS NULL" : "1 = 0";
                    Add(SqlDbType.NVarChar, value, -1);
                    return negated ? $"({name} IS NULL OR NOT {Same(ordinal)})" : Same(ordinal);
                case bool value:
                    if (column.Type != "bit") return "1 = 0";
                    Add(SqlDbType.Bit, value);
                    return $"{name} {symbol} {parameter}";
                case Guid value:
                    if (column.Type != "uniqueidentifier") return "1 = 0";
                    Add(SqlDbType.UniqueIdentifier, value);
                    return $"{name} {symbol} {parameter}";
                case int or long:
                    if (column.Type is not ("tinyint" or "smallint" or "int" or "bigint")) return "1 = 0";
                    Add(SqlDbType.BigInt, Convert.ToInt64(filter.Value, CultureInfo.InvariantCulture));
                    var range = filter.Value is int ? $" AND {name} BETWEEN -2147483648 AND 2147483647" : "";
                    return $"(CONVERT(bigint, {name}) {symbol} {parameter}{range})";
                case double value:
                    if (column.Type is not ("real" or "float")) return "1 = 0";
                    Add(SqlDbType.Float, value);
                    return $"CONVERT(float, {name}) {symbol} {parameter}";
                case DateTime value:
                    // A value without a zone is read as UTC.
                    if (column.Type == "datetimeoffset")
                    {
                        Add(SqlDbType.DateTimeOffset, new DateTimeOffset(value, TimeSpan.Zero));
                        return $"{name} {symbol} {parameter}";
                    }
                    if (column.Type is not ("datetime" or "datetime2" or "smalldatetime")) return "1 = 0";
                    Add(SqlDbType.DateTime2, value);
                    return $"CONVERT(datetime2(7), {name}) {symbol} {parameter}";
                default:
                    throw new ArgumentException("Unsupported native literal.");
            }
        }

        private static NativeRecord ReadNativeRow(SqlDataReader reader, string table, int keyCount, IReadOnlyList<NativeColumn> columns)
        {
            var key = JsonSerializer.Serialize(Enumerable.Range(0, keyCount).Select(reader.GetString).ToArray());
            var fields = new Dictionary<string, object>(StringComparer.Ordinal);
            for (var index = 0; index < columns.Count; index++)
                fields[columns[index].Name] = reader.IsDBNull(keyCount + index) ? null! : ToScalar(columns[index], reader.GetValue(keyCount + index));
            return new NativeRecord(table, key, fields);
        }

        private static bool IsExactNumber(NativeColumn column) => column.Type is "decimal" or "numeric" or "money" or "smallmoney";

        /// <summary>Types SqlClient maps to a supported scalar are read as they are; everything else as text.</summary>
        private static string Projection(NativeColumn column)
        {
            var name = "t." + Bracket(column.Name);
            return column.Type switch
            {
                "bit" or "tinyint" or "smallint" or "int" or "bigint" or "real" or "float" or "uniqueidentifier"
                    or "date" or "datetime" or "datetime2" or "smalldatetime" or "datetimeoffset"
                    or "binary" or "varbinary" or "image" or "timestamp" or "varchar" or "nvarchar" or "char" or "nchar" or "text" or "ntext" => name,
                "money" or "smallmoney" => $"CONVERT(nvarchar(100), {name}, 2)",
                "hierarchyid" or "geometry" or "geography" => $"{name}.ToString()",
                _ => $"CONVERT(nvarchar(max), {name})"
            };
        }

        private static object ToScalar(NativeColumn column, object value) => value switch
        {
            byte small => (int)small,
            short small => (int)small,
            float single => (double)single,
            byte[] bytes => Convert.ToBase64String(bytes),
            DateTimeOffset offset => offset.UtcDateTime,
            DateTime stamp => DateTime.SpecifyKind(stamp, DateTimeKind.Utc),
            // Exact numbers are read as text: values outside decimal's range stay text instead of failing the page.
            string text when IsExactNumber(column) && decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var exact) => exact,
            _ => value
        };

        private static string KeyStyle(NativeColumn column) => column.Type switch
        {
            "datetime" or "datetime2" or "smalldatetime" or "datetimeoffset" or "date" or "time" => ", 126",
            "real" or "float" => ", 3",
            "binary" or "varbinary" => ", 1",
            "money" or "smallmoney" => ", 2",
            _ => ""
        };

        private static string KeyText(NativeColumn column) => $"CONVERT(nvarchar(4000), t.{Bracket(column.Name)}{KeyStyle(column)})";

        private static List<NativeColumn> Keys(IReadOnlyList<NativeColumn> columns) =>
            columns.Where(column => column.KeyPosition > 0).OrderBy(column => column.KeyPosition).ToList();

        private static string Bracket(string identifier) => "[" + identifier.Replace("]", "]]") + "]";

        private static async Task<SqlConnection> OpenNativeAsync(NativeConnection? supplied, CancellationToken cancellationToken)
        {
            if (supplied == null)
                throw new NativeConnectionRefusedException("SQL Server native import has no configured store: send a connection.");
            var target = NativeTarget.Parse(supplied);
            var username = supplied.Require("username");
            var password = supplied.Require("password");
            var trust = string.Equals(supplied.Optional("trustServerCertificate"), "true", StringComparison.OrdinalIgnoreCase);
            if (trust && !NativeConnectionGuard.AllowPrivate)
                throw new NativeConnectionRefusedException("The server certificate must be valid; 'trustServerCertificate' is only for private development hosts.");
            // The host is resolved once, through the guard, and the driver connects to that address; the certificate is still
            // checked against the name the caller gave.
            var address = await NativeConnectionGuard.ResolvePinnedAddressAsync(target.Host, cancellationToken).ConfigureAwait(false);
            var settings = new SqlConnectionStringBuilder
            {
                // "tcp:address,port" rules out named pipes, shared memory, named instances and LocalDB.
                DataSource = $"tcp:{address},{target.Port}", InitialCatalog = target.Database, UserID = username, Password = password,
                Encrypt = true, TrustServerCertificate = trust, HostNameInCertificate = target.Host, Pooling = false,
                ApplicationIntent = ApplicationIntent.ReadOnly,
                ConnectTimeout = (int)Math.Ceiling(NativeImportOptions.ConnectTimeout.TotalSeconds)
            };
            var connection = new SqlConnection(settings.ConnectionString);
            try
            {
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                return connection;
            }
            catch
            {
                await connection.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        private static SqlCommand NativeCommand(SqlConnection connection) => new SqlCommand("", connection)
        {
            CommandTimeout = (int)Math.Ceiling(NativeImportOptions.ReadTimeout.TotalSeconds)
        };

        private static async Task<List<NativeTable>> NativeTablesAsync(SqlConnection connection, NativeTarget target, CancellationToken cancellationToken)
        {
            await using var command = NativeCommand(connection);
            command.CommandText =
                "SELECT t.name, CASE WHEN EXISTS(SELECT 1 FROM sys.indexes i WHERE i.object_id = t.object_id AND i.is_primary_key = 1) THEN 1 ELSE 0 END, " +
                "(SELECT SUM(p.rows) FROM sys.partitions p WHERE p.object_id = t.object_id AND p.index_id IN (0, 1)) " +
                "FROM sys.tables t WHERE t.schema_id = SCHEMA_ID(@schema) AND t.is_ms_shipped = 0 AND t.name NOT LIKE 'OASIS%' " +
                "AND HAS_PERMS_BY_NAME(QUOTENAME(@schema) + '.' + QUOTENAME(t.name), 'OBJECT', 'SELECT') = 1 ORDER BY t.name";
            command.Parameters.Add(new SqlParameter("@schema", SqlDbType.NVarChar, 128) { Value = target.Schema });
            var tables = new List<NativeTable>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var name = reader.GetString(0);
                if (target.Tables != null && !target.Tables.Contains(name, StringComparer.Ordinal)) continue;
                tables.Add(new NativeTable(name, reader.GetInt32(1) == 1, reader.IsDBNull(2) ? null : reader.GetInt64(2)));
            }
            return tables;
        }

        private static async Task<(NativeTable, List<NativeColumn>)> NativeTableAsync(SqlConnection connection, NativeTarget target,
            string sourceName, CancellationToken cancellationToken)
        {
            var table = (await NativeTablesAsync(connection, target, cancellationToken).ConfigureAwait(false))
                .FirstOrDefault(item => item.Name == sourceName)
                ?? throw new ArgumentException($"'{sourceName}' is not an importable table in schema '{target.Schema}'.");
            if (!table.HasPrimaryKey)
                throw new ArgumentException($"'{sourceName}' has no primary key, so its rows have no stable identity.");

            await using var command = NativeCommand(connection);
            command.CommandText =
                "SELECT c.name, COALESCE(TYPE_NAME(c.system_type_id), TYPE_NAME(c.user_type_id)), c.max_length, c.precision, c.scale, " +
                "CAST(COALESCE(ic.key_ordinal, 0) AS int) FROM sys.columns c " +
                "LEFT JOIN sys.indexes i ON i.object_id = c.object_id AND i.is_primary_key = 1 " +
                "LEFT JOIN sys.index_columns ic ON ic.object_id = c.object_id AND ic.index_id = i.index_id AND ic.column_id = c.column_id " +
                "WHERE c.object_id = OBJECT_ID(QUOTENAME(@schema) + '.' + QUOTENAME(@table)) ORDER BY c.column_id";
            command.Parameters.Add(new SqlParameter("@schema", SqlDbType.NVarChar, 128) { Value = target.Schema });
            command.Parameters.Add(new SqlParameter("@table", SqlDbType.NVarChar, 128) { Value = table.Name });
            var columns = new List<NativeColumn>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var type = reader.GetString(1);
                int length = reader.GetInt16(2), precision = reader.GetByte(3), scale = reader.GetByte(4);
                var declaration = type switch
                {
                    "varchar" or "char" or "varbinary" or "binary" => $"{type}({(length < 0 ? "max" : length.ToString(CultureInfo.InvariantCulture))})",
                    "nvarchar" or "nchar" => $"{type}({(length < 0 ? "max" : (length / 2).ToString(CultureInfo.InvariantCulture))})",
                    "decimal" or "numeric" => $"{type}({precision},{scale})",
                    "datetime2" or "datetimeoffset" or "time" => $"{type}({scale})",
                    _ => type
                };
                columns.Add(new NativeColumn(reader.GetString(0), type, declaration, reader.GetInt32(5)));
            }
            return (table, columns);
        }

        private static bool IsNativeFailure(Exception cause) =>
            cause is SqlException or InvalidOperationException or ArgumentException or FormatException or JsonException or TimeoutException;

        private static void NativeFailure<T>(OASISResult<T> result, Exception cause, string action, string code)
        {
            var refused = cause is NativeConnectionRefusedException;
            // Driver messages can carry connection details, so only our own refusals and argument errors are passed on.
            OASISErrorHandling.HandleError(ref result, refused ? cause.Message : cause is ArgumentException ? $"{action} {cause.Message}" : action);
            result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
        }

        private static OASISResult<IReadOnlyList<NativeRecord>> NativeQueryError(string code, string message)
        {
            var result = new OASISResult<IReadOnlyList<NativeRecord>>();
            OASISErrorHandling.HandleError(ref result, message);
            result.ErrorCode = code;
            return result;
        }

        private sealed record NativeTable(string Name, bool HasPrimaryKey, long? Rows);
        private sealed record NativeColumn(string Name, string Type, string Declaration, int KeyPosition);

        private sealed record NativeTarget(string Host, int Port, string Database, string Schema, string[]? Tables)
        {
            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                var host = connection.Require("host").Trim();
                if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
                    throw new NativeConnectionRefusedException("'host' must be one host name or IP address.");
                var port = 1433;
                var portText = connection.Optional("port");
                if (portText != null && (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535))
                    throw new NativeConnectionRefusedException("'port' must be a number from 1 to 65535.");
                var schema = connection.Optional("schema") ?? "dbo";
                if (schema.Equals("sys", StringComparison.OrdinalIgnoreCase) || schema.Equals("INFORMATION_SCHEMA", StringComparison.OrdinalIgnoreCase))
                    throw new NativeConnectionRefusedException("System schemas cannot be imported.");
                var database = connection.Require("database");
                if (new[] { "master", "model", "msdb", "tempdb" }.Contains(database, StringComparer.OrdinalIgnoreCase))
                    throw new NativeConnectionRefusedException("System databases cannot be imported.");
                var tables = connection.Optional("tables")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                return new NativeTarget(host, port, database, schema, tables);
            }
        }
    }
}
