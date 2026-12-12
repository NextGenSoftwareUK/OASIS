#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using Oracle.ManagedDataAccess.Client;


namespace NextGenSoftware.OASIS.API.Providers.OracleDBOASIS
{
    /// <summary>
    /// Virtual mapping queries over the caller's Oracle tables. Typed predicates run in the server before the primary-key
    /// ordered limit; rows keep the identity and values native import gives them.
    /// </summary>
    public partial class OracleDBOASIS : INativeDataQueryProvider
    {
        private const int MaximumNativeQueryBytes = 1024 * 1024;

        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("Virtual Oracle reads need a named connection.")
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
                await using var database = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                var tables = await NativeTablesAsync(database, target, cancellationToken).ConfigureAwait(false);
                if (!tables.TryGetValue(sourceName, out var keys))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "Select a keyed table of the connection's schema.");
                var columns = await QueryColumnsAsync(database, target, sourceName, cancellationToken).ConfigureAwait(false);
                if (filters.Any(filter => !columns.ContainsKey(filter.Field)) || fields.Any(field => !columns.ContainsKey(field)))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "The filter and projection must select named table columns.");

                await using var command = database.CreateCommand();
                command.BindByName = true;
                command.CommandTimeout = (int)NativeImportOptions.ReadTimeout.TotalSeconds;
                command.InitialLOBFetchSize = -1;
                var predicates = filters.Select((filter, index) => NativePredicate(columns[filter.Field], filter, index, command)).ToList();
                var selected = keys.Select(key => key.Name).Concat(fields).Distinct(StringComparer.Ordinal).ToList();
                command.CommandText = $"SELECT {string.Join(", ", selected.Select(Quote))} FROM {Quote(target.Schema)}.{Quote(sourceName)} " +
                    $"WHERE {string.Join(" AND ", predicates)} ORDER BY {string.Join(", ", keys.Select(key => Quote(key.Name)))} " +
                    $"FETCH FIRST {limit} ROWS ONLY";

                var records = new List<NativeRecord>(limit);
                long remaining = MaximumNativeQueryBytes;
                await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var row = new Dictionary<string, object>(StringComparer.Ordinal);
                    for (var index = 0; index < reader.FieldCount; index++)
                        row[selected[index]] = NativeValue(reader, index);
                    var identity = JsonSerializer.Serialize(keys.Select(key => KeyText(row[key.Name])).ToArray());
                    var projected = fields.ToDictionary(field => field, field => row[field], StringComparer.Ordinal);
                    remaining -= projected.Values.Sum(value => value is string text ? Encoding.UTF8.GetByteCount(text) : (long)sizeof(long));
                    if (remaining < 0)
                        return NativeQueryError("NATIVE_QUERY_PAYLOAD_LIMIT", "The native Oracle projection exceeds the virtual query byte limit.");
                    records.Add(new NativeRecord(sourceName, identity, projected));
                }
                return new OASISResult<IReadOnlyList<NativeRecord>> { Result = records.AsReadOnly(), IsLoaded = true };
            }
            catch (NativeConnectionRefusedException cause)
            {
                return NativeQueryError("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                return NativeQueryError("NATIVE_QUERY_FAILED", "The native Oracle query failed.");
            }
        }

        private sealed record QueryColumn(string Name, string Type, int? Scale);

        private static async Task<Dictionary<string, QueryColumn>> QueryColumnsAsync(OracleConnection database, NativeTarget target,
            string table, CancellationToken cancellationToken)
        {
            await using var command = database.CreateCommand();
            command.BindByName = true;
            command.CommandTimeout = (int)NativeImportOptions.ReadTimeout.TotalSeconds;
            command.CommandText = "SELECT column_name, data_type, data_scale FROM all_tab_columns WHERE owner = :owner AND table_name = :name";
            command.Parameters.Add("owner", OracleDbType.Varchar2).Value = target.Schema;
            command.Parameters.Add("name", OracleDbType.Varchar2).Value = table;
            var columns = new Dictionary<string, QueryColumn>(StringComparer.Ordinal);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                columns[reader.GetString(0)] = new QueryColumn(reader.GetString(0), reader.GetString(1),
                    reader.IsDBNull(2) ? null : Convert.ToInt32(reader.GetValue(2), CultureInfo.InvariantCulture));
            return columns;
        }

        private static string NativePredicate(QueryColumn column, NativeRecordFilter filter, int index, OracleCommand command)
        {
            var name = Quote(column.Name);
            var parameter = ":m" + index;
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
            var negated = filter.Operator == CosmicQueryComparisonOperator.NotEqual;
            // CHAR is stored padded, so it is not treated as the string it was written as. Oracle stores '' as NULL.
            var isText = column.Type is "VARCHAR2" or "NVARCHAR2";
            void Add(OracleDbType type, object value) => command.Parameters.Add("m" + index, type).Value = value;
            var mismatch = negated ? $"{name} IS NULL" : "1 = 0";

            if (filter.Function == NativeRecordFunction.Utf16Length)
            {
                if (!isText) return "1 = 0";
                Add(OracleDbType.Decimal, Convert.ToDecimal(filter.Value, CultureInfo.InvariantCulture));
                return $"LENGTH2({name}) {symbol} {parameter}";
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
                        Add(column.Type == "NVARCHAR2" ? OracleDbType.NVarchar2 : OracleDbType.Varchar2, literal);
                        match = filter.Function switch
                        {
                            NativeRecordFunction.Contains => $"INSTR({name}, {parameter}) > 0",
                            NativeRecordFunction.StartsWith => $"SUBSTR({name}, 1, LENGTH({parameter})) = {parameter}",
                            NativeRecordFunction.EndsWith => $"SUBSTR({name}, -LENGTH({parameter})) = {parameter}",
                            _ => throw new ArgumentException("Unsupported native predicate function.")
                        };
                    }
                }
                // A missing value does not match, so its negation is true. CASE keeps a NULL comparison from being "unknown".
                return $"CASE WHEN {match} THEN 1 ELSE 0 END = {(negated ? 0 : 1)}";
            }

            switch (filter.Value)
            {
                case string value:
                    if (!isText) return mismatch;
                    if (value.Length == 0) return negated ? "1 = 1" : "1 = 0";
                    Add(column.Type == "NVARCHAR2" ? OracleDbType.NVarchar2 : OracleDbType.Varchar2, value);
                    return negated ? $"({name} IS NULL OR {name} <> {parameter})" : $"{name} = {parameter}";
                case bool:
                case Guid:
                    // Import reads neither type from Oracle columns, so no stored value equals one.
                    return mismatch;
                case int or long:
                    if (column.Type != "NUMBER" || column.Scale != 0) return "1 = 0";
                    Add(OracleDbType.Decimal, Convert.ToDecimal(filter.Value, CultureInfo.InvariantCulture));
                    var range = filter.Value is int ? $" AND {name} BETWEEN -2147483648 AND 2147483647" : "";
                    return $"({name} {symbol} {parameter}{range})";
                case double value:
                    if (column.Type is not ("BINARY_DOUBLE" or "BINARY_FLOAT")) return "1 = 0";
                    Add(OracleDbType.BinaryDouble, value);
                    return $"TO_BINARY_DOUBLE({name}) {symbol} {parameter}";
                case DateTime value:
                    var zoneless = column.Type == "DATE" || column.Type.StartsWith("TIMESTAMP", StringComparison.Ordinal)
                        && !column.Type.Contains("ZONE");
                    if (!zoneless) return "1 = 0";
                    Add(OracleDbType.Varchar2, value.ToString(DateFormat, CultureInfo.InvariantCulture));
                    return $"{name} {symbol} TO_TIMESTAMP({parameter}, '{OracleDateFormat}')";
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
