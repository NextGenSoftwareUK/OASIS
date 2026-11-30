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

namespace NextGenSoftware.OASIS.API.Providers.ClickHouseOASIS
{
    /// <summary>
    /// Virtual holon reads: typed predicates run in ClickHouse before the key-ordered limit, over the same read-only HTTP
    /// requests as import. Offered only for tables whose sorting key is proven unique, so a virtual row and its imported
    /// holon share the <c>key:[…]</c> identity; hash-identified tables are refused. A literal whose type does not fit the
    /// column matches nothing; missing values only satisfy string inequality and negated string matches.
    /// </summary>
    public partial class ClickHouseOASIS : INativeDataQueryProvider
    {
        private const int MaximumNativeQueryBytes = 1024 * 1024;

        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("Virtual ClickHouse reads need a named connection.")
                : DescribeNativeConnection(connection)!;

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

            try
            {
                var target = Parse(connection);
                if (!(await TablesAsync(connection, target, cancellationToken)).ContainsKey(sourceName))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "Select an importable table.");
                var columns = await ColumnsAsync(connection, target, sourceName, cancellationToken);
                var byName = columns.ToDictionary(column => column.Name, StringComparer.Ordinal);
                if (filters.Any(filter => !byName.ContainsKey(filter.Field)) || fields.Any(field => !byName.ContainsKey(field)))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "The filter and projection must select named table columns.");

                var keys = columns.Where(column => column.InKey).ToList();
                var table = Quote(target.Database) + "." + Quote(sourceName);
                if (!await UsesKeyAsync(connection, target, table, keys, cancellationToken))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "Virtual reads need a table whose sorting key is proven unique.");

                var selected = fields.Select(field => byName[field]).ToList();
                var parameters = new Dictionary<string, string>();
                var predicates = filters.Select((filter, index) => NativePredicate(byName[filter.Field], filter, index, parameters)).ToList();
                var select = string.Join(", ", keys.Select((key, i) => $"toString({Quote(key.Name)}) AS k{i}")
                    .Concat(selected.Select((column, i) => $"{Quote(column.Name)} AS v{i}")));
                using var answer = await QueryAsync(connection, target,
                    $"SELECT {select} FROM {table} WHERE {string.Join(" AND ", predicates)} ORDER BY {string.Join(", ", keys.Select(key => Quote(key.Name)))} LIMIT {limit}",
                    parameters, 30, cancellationToken);

                var records = new List<NativeRecord>(limit);
                long remaining = MaximumNativeQueryBytes;
                foreach (var row in answer.RootElement.GetProperty("data").EnumerateArray())
                {
                    var key = "key:" + JsonSerializer.Serialize(keys.Select((_, i) => row.GetProperty("k" + i).GetString()).ToArray());
                    var values = new Dictionary<string, object>(StringComparer.Ordinal);
                    for (var i = 0; i < selected.Count; i++)
                    {
                        var value = NativeValue(selected[i].Type, row.GetProperty("v" + i));
                        remaining -= value is string text ? Encoding.UTF8.GetByteCount(text) : sizeof(long);
                        values[selected[i].Name] = value!;
                    }
                    if (remaining < 0)
                        return NativeQueryError("NATIVE_QUERY_PAYLOAD_LIMIT", "The native ClickHouse projection exceeds the virtual query byte limit.");
                    records.Add(new NativeRecord(sourceName, key, values));
                }
                return new OASISResult<IReadOnlyList<NativeRecord>> { Result = records.AsReadOnly(), IsLoaded = true };
            }
            catch (NativeConnectionRefusedException cause)
            {
                return NativeQueryError("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                return NativeQueryError("NATIVE_QUERY_FAILED", "The native ClickHouse query failed.");
            }
        }

        private static OASISResult<IReadOnlyList<NativeRecord>> NativeQueryError(string code, string message)
        {
            var result = new OASISResult<IReadOnlyList<NativeRecord>>();
            OASISErrorHandling.HandleError(ref result, message);
            result.ErrorCode = code;
            return result;
        }

        private static string BaseType(string type)
        {
            while (true)
            {
                var wrapper = new[] { "LowCardinality(", "Nullable(" }.FirstOrDefault(prefix => type.StartsWith(prefix, StringComparison.Ordinal));
                if (wrapper == null) return type;
                type = type.Substring(wrapper.Length, type.Length - wrapper.Length - 1);
            }
        }

        // A query parameter's value is read as escaped text.
        private static string Parameter(string value) =>
            value.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\0", "\\0");

        /// <summary>One parameterised predicate. Column names come from the catalogue; literals travel as query parameters.</summary>
        private static string NativePredicate(Column column, NativeRecordFilter filter, int index, Dictionary<string, string> parameters)
        {
            var name = Quote(column.Name);
            var type = BaseType(column.Type);
            var symbol = filter.Operator switch
            {
                CosmicQueryComparisonOperator.Equal => "=",
                CosmicQueryComparisonOperator.NotEqual => "!=",
                CosmicQueryComparisonOperator.GreaterThan => ">",
                CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
                CosmicQueryComparisonOperator.LessThan => "<",
                CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
                _ => throw new ArgumentException("Unknown native comparison.")
            };
            string Add(string declared, string value)
            {
                parameters["m" + index] = value;
                return "{m" + index.ToString(CultureInfo.InvariantCulture) + ":" + declared + "}";
            }
            // FixedString is zero padded, so it is not treated as the string it was written as.
            var isText = type == "String";
            var negated = filter.Operator == CosmicQueryComparisonOperator.NotEqual;

            if (filter.Function == NativeRecordFunction.Utf16Length)
            {
                if (!isText) return "0";
                var bound = Add("Int64", ((long)filter.Value).ToString(CultureInfo.InvariantCulture));
                // UTF-16 counts a character outside the Basic Multilingual Plane twice; those start with a UTF-8 byte of 0xF0 or more.
                // Bytes are counted directly because the server's regular expressions do not match those code points.
                return $"ifNull(toInt64(lengthUTF8({name}) + arrayCount(b -> reinterpretAsUInt8(b) >= 240, splitByString('', assumeNotNull({name})))) {symbol} {bound} AND isNotNull({name}), 0)";
            }
            if (filter.Function != NativeRecordFunction.None)
            {
                var match = "0";
                if (isText)
                {
                    var literal = Add("String", Parameter((string)filter.Value));
                    match = filter.Function switch
                    {
                        NativeRecordFunction.Contains => $"position({name}, {literal}) > 0",
                        NativeRecordFunction.StartsWith => $"startsWith({name}, {literal})",
                        NativeRecordFunction.EndsWith => $"endsWith({name}, {literal})",
                        _ => throw new ArgumentException("Unsupported native predicate function.")
                    };
                    match = $"ifNull({match}, 0)";
                }
                return negated ? $"NOT ({match})" : $"({match})";
            }

            switch (filter.Value)
            {
                case string value:
                    if (!isText) return negated ? $"isNull({name})" : "0";
                    var text = Add("String", Parameter(value));
                    return negated ? $"({name} != {text} OR isNull({name}))" : $"{name} = {text}";
                case bool value:
                    return type == "Bool" ? $"{name} {symbol} {Add("Bool", value ? "true" : "false")}" : "0";
                case Guid value:
                    return type == "UUID" ? $"{name} {symbol} {Add("UUID", value.ToString("D"))}" : "0";
                case int or long:
                    if (type is not ("Int8" or "Int16" or "Int32" or "Int64" or "UInt8" or "UInt16" or "UInt32" or "UInt64")) return "0";
                    var number = Add("Int64", Convert.ToInt64(filter.Value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture));
                    var range = filter.Value is int ? $" AND {name} >= -2147483648 AND {name} <= 2147483647" : "";
                    return $"({name} {symbol} {number}{range})";
                case double value:
                    return type is "Float32" or "Float64"
                        ? $"(toFloat64({name}) {symbol} {Add("Float64", value.ToString("R", CultureInfo.InvariantCulture))} AND isFinite({name}))"
                        : "0";
                case DateTime value:
                    if (type != "DateTime" && !type.StartsWith("DateTime(", StringComparison.Ordinal) && !type.StartsWith("DateTime64(", StringComparison.Ordinal))
                        return "0";
                    return $"{name} {symbol} {Add("DateTime64(7, 'UTC')", value.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture))}";
                default:
                    throw new ArgumentException("Unsupported native literal.");
            }
        }
    }
}
