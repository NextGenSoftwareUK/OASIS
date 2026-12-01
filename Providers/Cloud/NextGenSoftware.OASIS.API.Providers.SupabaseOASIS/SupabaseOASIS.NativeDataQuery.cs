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

namespace NextGenSoftware.OASIS.API.Providers.SupabaseOASIS
{
    /// <summary>
    /// Virtual mapping queries over the caller's Supabase tables. Typed predicates run in PostgreSQL through PostgREST
    /// filters before the primary-key ordered limit; rows keep the identity and values native import gives them. Date,
    /// string-length and literals containing '*' are refused: PostgREST cannot express them exactly.
    /// </summary>
    public partial class SupabaseOASIS : INativeDataQueryProvider
    {
        private const int MaximumNativeQueryBytes = 1024 * 1024;

        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("Virtual Supabase reads need a named connection.")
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
                using var description = await GetNativeAsync(target, connection, "", cancellationToken).ConfigureAwait(false);
                var tables = await DescribeNativeTablesAsync(target, connection, cancellationToken).ConfigureAwait(false);
                if (!tables.TryGetValue(sourceName, out var keys) || keys.Count == 0)
                    return NativeQueryError("NATIVE_QUERY_INVALID", "Select an exposed table with a primary key.");
                var columns = description.RootElement.GetProperty("definitions").GetProperty(sourceName).GetProperty("properties")
                    .EnumerateObject().Where(column => NativeName.IsMatch(column.Name))
                    .ToDictionary(column => column.Name,
                        column => column.Value.TryGetProperty("format", out var format) ? format.GetString() ?? "" : "", StringComparer.Ordinal);
                if (filters.Any(filter => !columns.ContainsKey(filter.Field)) || fields.Any(field => !columns.ContainsKey(field)))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "The filter and projection must select named table columns.");

                var query = new StringBuilder("?select=")
                    .Append(string.Join(",", keys.Concat(fields).Distinct(StringComparer.Ordinal)))
                    .Append("&order=").Append(string.Join(",", keys.Select(key => key + ".asc")))
                    .Append("&limit=").Append(limit);
                foreach (var filter in filters) query.Append('&').Append(NativePredicate(filter, columns[filter.Field], keys[0]));
                using var answer = await GetNativeAsync(target, connection, sourceName + query, cancellationToken).ConfigureAwait(false);

                var records = new List<NativeRecord>(limit);
                long remaining = MaximumNativeQueryBytes;
                foreach (var row in answer.RootElement.EnumerateArray())
                {
                    var projected = fields.ToDictionary(field => field, field => NativeValue(row.GetProperty(field)), StringComparer.Ordinal);
                    remaining -= projected.Values.Sum(value => value is string text ? Encoding.UTF8.GetByteCount(text) : (long)sizeof(long));
                    if (remaining < 0)
                        return NativeQueryError("NATIVE_QUERY_PAYLOAD_LIMIT", "The native Supabase projection exceeds the virtual query byte limit.");
                    records.Add(new NativeRecord(sourceName, JsonSerializer.Serialize(keys.Select(key => KeyText(row.GetProperty(key)))), projected));
                }
                return new OASISResult<IReadOnlyList<NativeRecord>> { Result = records.AsReadOnly(), IsLoaded = true };
            }
            catch (NativeConnectionRefusedException cause)
            {
                return NativeQueryError("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
            }
            catch (ArgumentException cause)
            {
                return NativeQueryError("NATIVE_QUERY_INVALID", cause.Message);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                return NativeQueryError("NATIVE_QUERY_FAILED", "The native Supabase query failed.");
            }
        }

        /// <summary>One PostgREST filter parameter. <paramref name="key"/> is a primary-key column, which is never null.</summary>
        private static string NativePredicate(NativeRecordFilter filter, string format, string key)
        {
            var column = filter.Field;
            var negated = filter.Operator == CosmicQueryComparisonOperator.NotEqual;
            var symbol = filter.Operator switch
            {
                CosmicQueryComparisonOperator.Equal or CosmicQueryComparisonOperator.NotEqual => "eq",
                CosmicQueryComparisonOperator.GreaterThan => "gt",
                CosmicQueryComparisonOperator.GreaterThanOrEqual => "gte",
                CosmicQueryComparisonOperator.LessThan => "lt",
                CosmicQueryComparisonOperator.LessThanOrEqual => "lte",
                _ => throw new ArgumentException("Unknown native comparison.")
            };
            static string Quoted(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
            // A missing value does not match, so its negation is true.
            string Match(string operation, string literal) => negated
                ? "or=" + Uri.EscapeDataString($"({column}.is.null,{column}.not.{operation}.{Quoted(literal)})")
                : column + "=" + operation + "." + Uri.EscapeDataString(literal);
            // The key column is never null, so "is null" matches nothing and "not null" everything.
            string Nothing() => key + "=is.null";
            string Mismatch() => negated ? column + "=is.null" : Nothing();
            var isText = format is "text" or "character varying";

            if (filter.Function == NativeRecordFunction.Utf16Length)
                throw new ArgumentException("Supabase cannot evaluate string length through its REST filters.");
            if (filter.Function != NativeRecordFunction.None)
            {
                var literal = (string)filter.Value;
                if (literal.Contains('*')) throw new ArgumentException("Supabase patterns cannot match a literal '*'.");
                if (!isText) return negated ? key + "=not.is.null" : Nothing();
                var escaped = literal.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
                var pattern = filter.Function switch
                {
                    NativeRecordFunction.Contains => "*" + escaped + "*",
                    NativeRecordFunction.StartsWith => escaped + "*",
                    NativeRecordFunction.EndsWith => "*" + escaped,
                    _ => throw new ArgumentException("Unsupported native predicate function.")
                };
                return Match("like", pattern);
            }

            var invariant = CultureInfo.InvariantCulture;
            var isInteger = format is "smallint" or "integer" or "bigint";
            return filter.Value switch
            {
                string value => isText ? Match(symbol, value) : Mismatch(),
                bool value => format == "boolean" && symbol == "eq" ? Match("eq", value ? "true" : "false") : Mismatch(),
                Guid value => format == "uuid" ? Match(symbol, value.ToString("D")) : Mismatch(),
                int value => isInteger ? Match(symbol, value.ToString(invariant)) : Mismatch(),
                long value => isInteger ? Match(symbol, value.ToString(invariant)) : Mismatch(),
                double value => format == "double precision" ? Match(symbol, value.ToString("R", invariant)) : Mismatch(),
                DateTime => throw new ArgumentException("Supabase import reads dates as text, so dates cannot be compared."),
                _ => throw new ArgumentException("Unsupported native literal.")
            };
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
