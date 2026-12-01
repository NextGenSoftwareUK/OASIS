#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS
{
    /// <summary>
    /// Virtual mapping queries over the caller's SurrealDB tables. Typed predicates run in SurrealQL with bound variables
    /// before the record-id ordered limit; rows keep the identity and values native import gives them. Date and
    /// string-length predicates are refused.
    /// </summary>
    public partial class SurrealDBOASIS : INativeDataQueryProvider
    {
        private const int MaximumNativeQueryBytes = 1024 * 1024;

        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("Virtual SurrealDB reads need a named connection.")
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
                var target = ParseNativeConnection(connection);
                if (!IsImportableIndex(sourceName) || target.Indexes.Count > 0 && !target.Indexes.Contains(sourceName, StringComparer.Ordinal))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "Select a table of the connection's database.");
                if (filters.Select(filter => filter.Field).Concat(fields).Any(field => field == "id"))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "id is the record identity, not a field.");
                var variables = new Dictionary<string, object>();
                var predicates = filters.Select((filter, index) => NativePredicate(filter, index, variables)).ToList();
                // The table name passed the identifier pattern, so it cannot carry query text.
                using var answer = await CallNativeQueryAsync(connection, target.Server,
                    $"SELECT * FROM `{sourceName}` WHERE {string.Join(" AND ", predicates)} ORDER BY id LIMIT {limit};",
                    variables, cancellationToken).ConfigureAwait(false);

                var records = new List<NativeRecord>(limit);
                long remaining = MaximumNativeQueryBytes;
                foreach (var record in answer.RootElement.GetProperty("result")[0].GetProperty("result").EnumerateArray())
                {
                    var projected = fields.ToDictionary(field => field,
                        field => record.TryGetProperty(field, out var value) ? NativeValue(value)! : null!, StringComparer.Ordinal);
                    remaining -= projected.Values.Sum(value => value is string text ? Encoding.UTF8.GetByteCount(text) : (long)sizeof(long));
                    if (remaining < 0)
                        return NativeQueryError("NATIVE_QUERY_PAYLOAD_LIMIT", "The native SurrealDB projection exceeds the virtual query byte limit.");
                    records.Add(new NativeRecord(sourceName, record.GetProperty("id").GetString()!, projected));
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
                return NativeQueryError("NATIVE_QUERY_FAILED", "The native SurrealDB query failed.");
            }
        }

        /// <summary>One statement through the RPC endpoint, which takes the values as typed JSON variables.</summary>
        private async Task<JsonDocument> CallNativeQueryAsync(NativeConnection connection, Uri server, string statement,
            Dictionary<string, object> variables, CancellationToken cancellationToken)
        {
            using var http = new HttpClient(NativeConnectionHandler(), disposeHandler: true)
            {
                Timeout = NativeImportOptions.ReadTimeout,
                MaxResponseContentBufferSize = MaximumNativeImportBytes
            };
            var body = JsonSerializer.Serialize(new { id = 1, method = "query", @params = new object[] { statement, variables } });
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(server, "rpc"))
            { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes(connection.Require("username") + ":" + connection.Require("password"))));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.Add("surreal-ns", connection.Require("namespace"));
            request.Headers.Add("surreal-db", connection.Require("database"));
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"SurrealDB answered {(int)response.StatusCode}.");
            var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
            if (!document.RootElement.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Array
                || result.GetArrayLength() != 1 || result[0].GetProperty("status").GetString() != "OK")
            {
                document.Dispose();
                throw new InvalidOperationException("SurrealDB did not complete the statement.");
            }
            return document;
        }

        private static string NativePredicate(NativeRecordFilter filter, int index, Dictionary<string, object> variables)
        {
            var field = "type::field($f" + index + ")";
            var value = "$v" + index;
            variables["f" + index] = filter.Field;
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
            // SurrealQL orders values of different types against each other, so every comparison is guarded by the type.
            // A missing value does not match, so its negation is true.
            string Match(string match) => negated ? $"!({match})" : $"({match})";
            // SurrealDB 3 renamed the type::is::* functions, so the guards use casts and value order, which 2 and 3 share:
            // only text equals its own text form, and numbers sort after every boolean and before every string.
            var isText = $"{field} = <string> {field}";
            var isNumber = $"{field} > true AND {field} < \"\"";
            var isBool = $"({field} = true OR {field} = false)";
            string Typed(string guard, object literal)
            {
                variables["v" + index] = literal;
                return Match($"{guard} AND {field} {symbol} {value}");
            }

            if (filter.Function == NativeRecordFunction.Utf16Length)
                throw new ArgumentException("SurrealDB cannot evaluate string length as virtual queries define it.");
            if (filter.Function != NativeRecordFunction.None)
            {
                var literal = (string)filter.Value;
                if (literal.Length == 0) return Match(isText);
                variables["v" + index] = literal;
                var function = filter.Function switch
                {
                    NativeRecordFunction.Contains => "contains",
                    NativeRecordFunction.StartsWith => "starts_with",
                    NativeRecordFunction.EndsWith => "ends_with",
                    _ => throw new ArgumentException("Unsupported native predicate function.")
                };
                return Match($"{isText} AND string::{function}({field}, {value})");
            }

            switch (filter.Value)
            {
                case string text: return Typed(isText, text);
                case bool flag: return Typed(isBool, flag);
                case Guid id:
                    variables["v" + index] = id.ToString("D");
                    return Match($"{isText} AND string::lowercase({field}) {symbol} {value}");
                case int number:
                    variables["v" + index] = number;
                    return Match($"{isNumber} AND {field} >= -2147483648 AND {field} <= 2147483647 AND {field} {symbol} {value}");
                case long number: return Typed(isNumber, number);
                case double number: return Typed(isNumber, number);
                case DateTime: throw new ArgumentException("SurrealDB import reads dates as text, so dates cannot be compared.");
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
