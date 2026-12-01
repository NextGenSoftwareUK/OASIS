#nullable enable
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.ArangoDBOASIS
{
    /// <summary>
    /// Virtual mapping queries over the caller's ArangoDB collections. Typed predicates run in AQL before the
    /// _key ordered limit; rows keep the identity and values native import gives them. Date and string-length
    /// predicates are refused: documents carry neither as a type.
    /// </summary>
    public partial class ArangoDBOASIS : INativeDataQueryProvider
    {
        private const int MaximumNativeQueryBytes = 1024 * 1024;

        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("Virtual ArangoDB reads need a named connection.")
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
                    return NativeQueryError("NATIVE_QUERY_INVALID", "Select a collection of the connection's database.");
                if (filters.Select(filter => filter.Field).Concat(fields).Any(field => field is "_key" or "_id" or "_rev"))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "_key, _id and _rev are the record identity, not fields.");
                var bind = new Dictionary<string, object> { ["@collection"] = sourceName, ["take"] = limit };
                var predicates = filters.Select((filter, index) => NativePredicate(filter, index, bind)).ToList();
                var query = JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    ["query"] = $"FOR d IN @@collection FILTER {string.Join(" AND ", predicates)} SORT d._key LIMIT @take RETURN d",
                    ["bindVars"] = bind,
                    ["batchSize"] = limit
                });
                using var answer = await SendNativeAsync(target, connection, HttpMethod.Post, "_api/cursor", query, cancellationToken)
                    .ConfigureAwait(false);
                if (answer.RootElement.GetProperty("hasMore").GetBoolean())
                    return NativeQueryError("NATIVE_QUERY_FAILED", "The native ArangoDB query failed.");

                var records = new List<NativeRecord>(limit);
                long remaining = MaximumNativeQueryBytes;
                foreach (var document in answer.RootElement.GetProperty("result").EnumerateArray())
                {
                    var projected = fields.ToDictionary(field => field,
                        field => document.TryGetProperty(field, out var value) ? NativeValue(value) : null!, StringComparer.Ordinal);
                    remaining -= projected.Values.Sum(value => value is string text ? Encoding.UTF8.GetByteCount(text) : (long)sizeof(long));
                    if (remaining < 0)
                        return NativeQueryError("NATIVE_QUERY_PAYLOAD_LIMIT", "The native ArangoDB projection exceeds the virtual query byte limit.");
                    records.Add(new NativeRecord(sourceName, document.GetProperty("_key").GetString()!, projected));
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
                return NativeQueryError("NATIVE_QUERY_FAILED", "The native ArangoDB query failed.");
            }
        }

        private static string NativePredicate(NativeRecordFilter filter, int index, Dictionary<string, object> bind)
        {
            var field = "d[@f" + index + "]";
            var value = "@v" + index;
            bind["f" + index] = filter.Field;
            var negated = filter.Operator == CosmicQueryComparisonOperator.NotEqual;
            var symbol = filter.Operator switch
            {
                CosmicQueryComparisonOperator.Equal or CosmicQueryComparisonOperator.NotEqual => "==",
                CosmicQueryComparisonOperator.GreaterThan => ">",
                CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
                CosmicQueryComparisonOperator.LessThan => "<",
                CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
                _ => throw new ArgumentException("Unknown native comparison.")
            };
            // AQL orders values of different types against each other, so every comparison is guarded by the type.
            // A missing value does not match, so its negation is true.
            string Match(string match) => negated ? $"!({match})" : $"({match})";
            string Typed(string guard, object literal)
            {
                bind["v" + index] = literal;
                return Match($"{guard}({field}) && {field} {symbol} {value}");
            }

            if (filter.Function == NativeRecordFunction.Utf16Length)
                throw new ArgumentException("ArangoDB cannot evaluate string length as virtual queries define it.");
            if (filter.Function != NativeRecordFunction.None)
            {
                var literal = (string)filter.Value;
                // The attribute name is bound even when the literal is not needed.
                if (literal.Length == 0) return Match($"IS_STRING({field})");
                bind["v" + index] = literal;
                var test = filter.Function switch
                {
                    NativeRecordFunction.Contains => $"CONTAINS({field}, {value})",
                    NativeRecordFunction.StartsWith => $"STARTS_WITH({field}, {value})",
                    NativeRecordFunction.EndsWith => $"RIGHT({field}, CHAR_LENGTH({value})) == {value}",
                    _ => throw new ArgumentException("Unsupported native predicate function.")
                };
                return Match($"IS_STRING({field}) && {test}");
            }

            switch (filter.Value)
            {
                case string text: return Typed("IS_STRING", text);
                case bool flag: return Typed("IS_BOOL", flag);
                case Guid id:
                    bind["v" + index] = id.ToString("D");
                    return Match($"IS_STRING({field}) && LOWER({field}) {symbol} {value}");
                case int number:
                    bind["v" + index] = number;
                    return Match($"IS_NUMBER({field}) && {field} >= -2147483648 && {field} <= 2147483647 && {field} {symbol} {value}");
                case long number: return Typed("IS_NUMBER", number);
                case double number: return Typed("IS_NUMBER", number);
                case DateTime: throw new ArgumentException("ArangoDB documents carry no date type, so dates cannot be compared.");
                default: throw new ArgumentException("Unsupported native literal.");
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
