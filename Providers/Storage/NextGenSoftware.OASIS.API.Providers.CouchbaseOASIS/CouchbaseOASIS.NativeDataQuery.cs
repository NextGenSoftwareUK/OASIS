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

namespace NextGenSoftware.OASIS.API.Providers.CouchbaseOASIS
{
    /// <summary>
    /// Virtual mapping queries over the caller's Couchbase collections. Typed predicates run in the query service before
    /// the document-key ordered limit; rows keep the identity and values native import gives them. Date and string-length
    /// predicates are refused: documents carry neither as a type.
    /// </summary>
    public partial class CouchbaseOASIS : INativeDataQueryProvider
    {
        private const int MaximumNativeQueryBytes = 1024 * 1024;

        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("Virtual Couchbase reads need a named connection.")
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
                return NativeQueryError("NATIVE_QUERY_INVALID", "Select a collection, one to eight typed matches, fields and a row limit.");
            filters = NativeRecordFilter.Capture(filters);
            fields = fields.ToArray();
            try
            {
                var target = NativeTarget.Require(connection);
                if (!target.Allows(sourceName))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "Select a collection of the connection's bucket.");
                var arguments = new List<object>();
                var predicates = filters.Select(filter => NativePredicate(filter, arguments)).ToList();
                var parts = sourceName.Split('.');
                using var answer = await QueryNativeAsync(target, connection,
                    $"SELECT META(d).id AS id, d AS doc FROM `{target.Bucket}`.`{parts[0]}`.`{parts[1]}` AS d " +
                    $"WHERE {string.Join(" AND ", predicates)} ORDER BY META(d).id LIMIT {limit}",
                    arguments.ToArray(), cancellationToken).ConfigureAwait(false);

                var records = new List<NativeRecord>(limit);
                long remaining = MaximumNativeQueryBytes;
                foreach (var row in answer.RootElement.GetProperty("results").EnumerateArray())
                {
                    var document = row.GetProperty("doc");
                    var projected = fields.ToDictionary(field => field,
                        field => document.ValueKind == JsonValueKind.Object && document.TryGetProperty(field, out var value)
                            ? NativeValue(value) : null!, StringComparer.Ordinal);
                    remaining -= projected.Values.Sum(value => value is string text ? Encoding.UTF8.GetByteCount(text) : (long)sizeof(long));
                    if (remaining < 0)
                        return NativeQueryError("NATIVE_QUERY_PAYLOAD_LIMIT", "The native Couchbase projection exceeds the virtual query byte limit.");
                    records.Add(new NativeRecord(sourceName, row.GetProperty("id").GetString()!, projected));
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
                return NativeQueryError("NATIVE_QUERY_FAILED", "The native Couchbase query failed.");
            }
        }

        private static string NativePredicate(NativeRecordFilter filter, List<object> arguments)
        {
            if (filter.Field.IndexOfAny(new[] { '`', '\\' }) >= 0)
                throw new ArgumentException("Field names containing backticks or backslashes cannot be queried.");
            var field = "d.`" + filter.Field + "`";
            var negated = filter.Operator == CosmicQueryComparisonOperator.NotEqual;
            var symbol = filter.Operator switch
            {
                CosmicQueryComparisonOperator.Equal or CosmicQueryComparisonOperator.NotEqual => "=",
                CosmicQueryComparisonOperator.GreaterThan => ">",
                CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
                CosmicQueryComparisonOperator.LessThan => "<",
                CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
                _ => throw new ArgumentException("Unknown native comparison.")
            };
            string Add(object value)
            {
                arguments.Add(value);
                return "$" + arguments.Count.ToString(CultureInfo.InvariantCulture);
            }
            // SQL++ orders values of different types against each other, so every comparison is guarded by the type.
            // A missing value does not match, so its negation is true.
            string Match(string match) => negated ? $"NOT IFMISSINGORNULL(({match}), FALSE)" : $"({match})";

            if (filter.Function == NativeRecordFunction.Utf16Length)
                throw new ArgumentException("Couchbase cannot evaluate string length as virtual queries define it.");
            if (filter.Function != NativeRecordFunction.None)
            {
                var literal = (string)filter.Value;
                if (literal.Length == 0) return Match($"ISSTRING({field})");
                var escaped = literal.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
                var pattern = filter.Function switch
                {
                    NativeRecordFunction.Contains => "%" + escaped + "%",
                    NativeRecordFunction.StartsWith => escaped + "%",
                    NativeRecordFunction.EndsWith => "%" + escaped,
                    _ => throw new ArgumentException("Unsupported native predicate function.")
                };
                return Match($"ISSTRING({field}) AND {field} LIKE {Add(pattern)}");
            }

            return filter.Value switch
            {
                string value => Match($"ISSTRING({field}) AND {field} {symbol} {Add(value)}"),
                bool value => Match($"ISBOOLEAN({field}) AND {field} {symbol} {Add(value)}"),
                Guid value => Match($"ISSTRING({field}) AND LOWER({field}) {symbol} {Add(value.ToString("D"))}"),
                int value => Match($"ISNUMBER({field}) AND {field} BETWEEN -2147483648 AND 2147483647 AND {field} {symbol} {Add(value)}"),
                long value => Match($"ISNUMBER({field}) AND {field} {symbol} {Add(value)}"),
                double value => Match($"ISNUMBER({field}) AND {field} {symbol} {Add(value)}"),
                DateTime => throw new ArgumentException("Couchbase documents carry no date type, so dates cannot be compared."),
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
