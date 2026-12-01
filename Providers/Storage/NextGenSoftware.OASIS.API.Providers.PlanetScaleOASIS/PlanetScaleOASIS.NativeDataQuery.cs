#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MySqlConnector;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.PlanetScaleOASIS
{
    /// <summary>
    /// Virtual mapping queries over the caller's MySQL, MariaDB or PlanetScale tables. Typed predicates run in the server
    /// before the primary-key ordered limit; rows keep the identity and values native import gives them.
    /// </summary>
    public partial class PlanetScaleOASIS : INativeDataQueryProvider
    {
        private const int MaximumNativeQueryBytes = 1024 * 1024;

        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("Virtual MySQL reads need a named connection.")
                : DescribeNativeConnection(connection);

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
            catch (ArgumentException cause)
            {
                return Task.FromResult(NativeQueryError("NATIVE_QUERY_INVALID", cause.Message));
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
            try
            {
                var target = NativeTarget.Require(connection);
                await using var mysql = await OpenNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                var table = (await NativeTablesAsync(mysql, target, cancellationToken).ConfigureAwait(false))
                    .FirstOrDefault(item => item.Name == sourceName);
                if (table == null || table.Keys.Count == 0)
                    return NativeQueryError("NATIVE_QUERY_INVALID", "Select a keyed table of the connection's database.");
                var columns = await QueryColumnsAsync(mysql, target, table.Name, cancellationToken).ConfigureAwait(false);
                if (filters.Any(filter => !columns.ContainsKey(filter.Field)) || fields.Any(field => !columns.ContainsKey(field)))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "The filter and projection must select named table columns.");

                await using var command = NativeCommand(mysql, "");
                var predicates = filters.Select((filter, index) => NativePredicate(columns[filter.Field], filter, index, command)).ToList();
                var selected = table.Keys.Select(key => key.Name).Concat(fields).Distinct(StringComparer.Ordinal).ToList();
                command.CommandText = $"SELECT {string.Join(", ", selected.Select(Quote))} FROM {Quote(table.Name)} " +
                    $"WHERE {string.Join(" AND ", predicates)} ORDER BY {string.Join(", ", table.Keys.Select(key => Quote(key.Name)))} LIMIT @take";
                command.Parameters.AddWithValue("@take", limit);

                var records = new List<NativeRecord>(limit);
                long remaining = MaximumNativeQueryBytes;
                await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var row = new Dictionary<string, object>(StringComparer.Ordinal);
                    for (var index = 0; index < reader.FieldCount; index++)
                        row[selected[index]] = reader.IsDBNull(index) ? null! : NativeValue(reader.GetValue(index));
                    var key = JsonSerializer.Serialize(table.Keys.Select(column => KeyText(row[column.Name])).ToArray());
                    var projected = fields.ToDictionary(field => field, field => row[field], StringComparer.Ordinal);
                    remaining -= projected.Values.Sum(value => value is string text ? Encoding.UTF8.GetByteCount(text) : (long)sizeof(long));
                    if (remaining < 0)
                        return NativeQueryError("NATIVE_QUERY_PAYLOAD_LIMIT", "The native MySQL projection exceeds the virtual query byte limit.");
                    records.Add(new NativeRecord(table.Name, key, projected));
                }
                return new OASISResult<IReadOnlyList<NativeRecord>> { Result = records.AsReadOnly(), IsLoaded = true };
            }
            catch (NativeConnectionRefusedException cause)
            {
                return NativeQueryError("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
            }
            catch (Exception cause) when (IsNativeFailure(cause))
            {
                return NativeQueryError("NATIVE_QUERY_FAILED", "The native MySQL query failed.");
            }
        }

        private sealed record QueryColumn(string Name, string Type, string ColumnType);

        private static async Task<Dictionary<string, QueryColumn>> QueryColumnsAsync(MySqlConnection connection, NativeTarget target,
            string table, CancellationToken cancellationToken)
        {
            await using var command = NativeCommand(connection,
                "SELECT COLUMN_NAME, DATA_TYPE, COLUMN_TYPE FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = @database AND TABLE_NAME = @table");
            command.Parameters.AddWithValue("@database", target.Database);
            command.Parameters.AddWithValue("@table", table);
            var columns = new Dictionary<string, QueryColumn>(StringComparer.Ordinal);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                columns[reader.GetString(0)] = new QueryColumn(reader.GetString(0), reader.GetString(1).ToLowerInvariant(),
                    reader.GetString(2).ToLowerInvariant());
            return columns;
        }

        private static string NativePredicate(QueryColumn column, NativeRecordFilter filter, int index, MySqlCommand command)
        {
            var name = Quote(column.Name);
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
            // char is stored padded, so it is not treated as the string it was written as. Text is compared as UTF-8 bytes:
            // ordinal, case sensitive and with trailing spaces significant on MySQL and MariaDB alike.
            var isText = column.Type is "varchar" or "tinytext" or "text" or "mediumtext" or "longtext";
            var bytes = $"CAST(CONVERT({name} USING utf8mb4) AS BINARY)";
            var literalBytes = $"CAST({parameter} AS BINARY)";
            var isBoolean = column.ColumnType == "tinyint(1)";
            var negated = filter.Operator == CosmicQueryComparisonOperator.NotEqual;
            void Add(object value) => command.Parameters.AddWithValue(parameter, value);

            if (filter.Function == NativeRecordFunction.Utf16Length)
            {
                if (!isText) return "1 = 0";
                Add(filter.Value);
                return $"LENGTH(CONVERT({name} USING utf16le)) / 2 {symbol} {parameter}";
            }
            if (filter.Function != NativeRecordFunction.None)
            {
                var match = "1 = 0";
                if (isText)
                {
                    var literal = (string)filter.Value;
                    if (literal.Length == 0) match = $"{name} IS NOT NULL";
                    else
                    {
                        Add(literal);
                        match = filter.Function switch
                        {
                            NativeRecordFunction.Contains => $"LOCATE({literalBytes}, {bytes}) > 0",
                            NativeRecordFunction.StartsWith => $"LEFT({bytes}, LENGTH({literalBytes})) = {literalBytes}",
                            NativeRecordFunction.EndsWith => $"RIGHT({bytes}, LENGTH({literalBytes})) = {literalBytes}",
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
                    Add(value);
                    return negated ? $"({name} IS NULL OR {bytes} <> {literalBytes})" : $"{bytes} = {literalBytes}";
                case bool value:
                    if (!isBoolean) return "1 = 0";
                    Add(value ? 1 : 0);
                    return $"{name} {symbol} {parameter}";
                case Guid value:
                    // The driver reads char(36) as a Guid, as import does.
                    if (column.ColumnType != "char(36)") return "1 = 0";
                    Add(value.ToString("D"));
                    return $"LOWER({name}) {symbol} {parameter}";
                case int or long:
                    if (isBoolean || column.Type is not ("tinyint" or "smallint" or "mediumint" or "int" or "bigint")) return "1 = 0";
                    Add(Convert.ToInt64(filter.Value, CultureInfo.InvariantCulture));
                    var range = filter.Value is int ? $" AND {name} BETWEEN -2147483648 AND 2147483647" : "";
                    return $"({name} {symbol} {parameter}{range})";
                case double value:
                    if (column.Type is not ("float" or "double")) return "1 = 0";
                    Add(value);
                    return $"({name} + 0e0) {symbol} {parameter}";
                case DateTime value:
                    // A datetime has no zone and is read as UTC; a timestamp is an instant whatever the session zone is.
                    Add(value.ToString("yyyy-MM-dd HH:mm:ss.ffffff", CultureInfo.InvariantCulture));
                    if (column.Type == "datetime") return $"{name} {symbol} CAST({parameter} AS DATETIME(6))";
                    if (column.Type == "timestamp")
                        return $"UNIX_TIMESTAMP({name}) {symbol} TIMESTAMPDIFF(MICROSECOND, '1970-01-01 00:00:00', CAST({parameter} AS DATETIME(6))) / 1000000";
                    return "1 = 0";
                default:
                    throw new ArgumentException("Unsupported native literal.");
            }
        }

        private static OASISResult<IReadOnlyList<NativeRecord>> NativeQueryError(string code, string message)
        {
            var result = new OASISResult<IReadOnlyList<NativeRecord>>();
            OASISErrorHandling.HandleError(ref result, message);
            result.ErrorCode = code;
            return result;
        }
    }
}
