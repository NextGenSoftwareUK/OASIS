using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.CouchDBOASIS
{
    /// <summary>
    /// Virtual mapping queries over a caller's CouchDB databases. Typed predicates run in CouchDB as one Mango _find sorted
    /// by _id before the limit; rows keep the identity and values native import gives them. CouchDB has no date type and
    /// cannot measure string length, so those predicates are refused.
    /// </summary>
    public partial class CouchDBOASIS : INativeDataQueryProvider
    {
        /// <summary>Set for a server that speaks this protocol but evaluates $regex as JavaScript, such as PouchDB Server.</summary>
        public bool NativeRegexIsJavaScript { get; init; }

        private const int MaximumNativeQueryBytes = 1024 * 1024;

        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("Virtual CouchDB reads need a named connection.")
                : DescribeNativeConnection(connection);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(
            string sourceName, string matchField, object matchValue, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null, CancellationToken cancellationToken = default) =>
            QueryNativeRecordsAsync(sourceName, new[] { new KeyValuePair<string, object>(matchField, matchValue) },
                fields, limit, connection, cancellationToken);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(
            string sourceName, IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null, CancellationToken cancellationToken = default)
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
            NativeConnection connection = null, CancellationToken cancellationToken = default)
        {
            if (connection == null || string.IsNullOrWhiteSpace(sourceName) || filters == null || filters.Count is < 1 or > 8 ||
                filters.Any(filter => filter == null) || fields == null || fields.Count is < 1 or > 32 ||
                fields.Any(string.IsNullOrWhiteSpace) || fields.Distinct(StringComparer.Ordinal).Count() != fields.Count ||
                limit is < 1 or > 100)
                return NativeQueryError("NATIVE_QUERY_INVALID", "Select a database, one to eight typed matches, fields and a row limit.");
            filters = NativeRecordFilter.Capture(filters);
            fields = fields.ToArray();
            try
            {
                var target = ParseNativeConnection(connection);
                if (!IsImportableDatabase(sourceName) || target.Databases.Count > 0 && !target.Databases.Contains(sourceName, StringComparer.Ordinal))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "Select an importable database of the connection.");
                var selector = new JsonObject
                {
                    ["$and"] = new JsonArray(filters.Select(filter => (JsonNode)NativeSelector(filter, NativeRegexIsJavaScript))
                        .Append(new JsonObject { ["_id"] = new JsonObject { ["$gt"] = null } }).ToArray())
                };
                var body = new JsonObject
                {
                    ["selector"] = selector, ["limit"] = limit,
                    ["sort"] = new JsonArray(new JsonObject { ["_id"] = "asc" })
                };

                using var http = new HttpClient(NativeConnectionHandler(), disposeHandler: true)
                {
                    Timeout = NativeImportOptions.ReadTimeout, MaxResponseContentBufferSize = 4 * MaximumNativeQueryBytes
                };
                using var request = new HttpRequestMessage(HttpMethod.Post,
                    new Uri(target.Server, Uri.EscapeDataString(sourceName) + "/_find"))
                { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
                var username = connection.Optional("username");
                if (username != null)
                    request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                        Convert.ToBase64String(Encoding.UTF8.GetBytes(username + ":" + connection.Require("password"))));
                using var response = await http.SendAsync(request, cancellationToken);
                if (!response.IsSuccessStatusCode) throw new InvalidDataException($"CouchDB answered {(int)response.StatusCode}.");
                using var answer = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken));

                var records = new List<NativeRecord>(limit);
                long remaining = MaximumNativeQueryBytes;
                foreach (var document in answer.RootElement.GetProperty("docs").EnumerateArray())
                {
                    var projected = fields.ToDictionary(field => field,
                        field => field is "_id" or "_rev" || !document.TryGetProperty(field, out var value) ? null : NativeValue(value),
                        StringComparer.Ordinal);
                    remaining -= projected.Values.Sum(value => value is string text ? Encoding.UTF8.GetByteCount(text) : (long)sizeof(long));
                    if (remaining < 0)
                        return NativeQueryError("NATIVE_QUERY_PAYLOAD_LIMIT", "The native CouchDB projection exceeds the virtual query byte limit.");
                    records.Add(new NativeRecord(sourceName, document.GetProperty("_id").GetString(), projected));
                }
                return new OASISResult<IReadOnlyList<NativeRecord>> { Result = records.AsReadOnly(), IsLoaded = true };
            }
            catch (NativeConnectionRefusedException cause)
            {
                return NativeQueryError("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
            }
            catch (NotSupportedException cause)
            {
                return NativeQueryError("NATIVE_QUERY_INVALID", cause.Message);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                return NativeQueryError("NATIVE_QUERY_FAILED", "The native CouchDB query failed.");
            }
        }

        private static JsonObject NativeSelector(NativeRecordFilter filter, bool javaScript)
        {
            if (filter.Field.StartsWith("$", StringComparison.Ordinal) || filter.Field.StartsWith("_", StringComparison.Ordinal))
                throw new NotSupportedException("Reserved CouchDB field names cannot be filtered.");
            // Mango reads a dot as a path into an object; an escaped dot is part of the name.
            var field = filter.Field.Replace("\\", "\\\\").Replace(".", "\\.");
            JsonObject Is(string operation, JsonNode value) => new() { [field] = new JsonObject { [operation] = value } };
            JsonObject All(params JsonNode[] terms) => new() { ["$and"] = new JsonArray(terms) };
            JsonObject Any(params JsonNode[] terms) => new() { ["$or"] = new JsonArray(terms) };
            var negated = filter.Operator == CosmicQueryComparisonOperator.NotEqual;
            var symbol = filter.Operator switch
            {
                CosmicQueryComparisonOperator.Equal => "$eq",
                CosmicQueryComparisonOperator.NotEqual => "$ne",
                CosmicQueryComparisonOperator.GreaterThan => "$gt",
                CosmicQueryComparisonOperator.GreaterThanOrEqual => "$gte",
                CosmicQueryComparisonOperator.LessThan => "$lt",
                CosmicQueryComparisonOperator.LessThanOrEqual => "$lte",
                _ => throw new NotSupportedException("Unknown native comparison.")
            };

            if (filter.Function == NativeRecordFunction.Utf16Length)
                throw new NotSupportedException("CouchDB cannot compare string length.");
            if (filter.Value is string or Guid)
            {
                // Text is matched with anchored regular expressions: ordinal, where Mango's $eq follows ICU collation.
                var literal = filter.Value is Guid guid ? guid.ToString("D") : (string)filter.Value;
                var pattern = EscapeRegex(literal);
                // CouchDB's PCRE needs \A and \z because ^ and $ also match around a final newline. A JavaScript server has
                // exact ^ and $, reads \A and \z as letters and has no inline (?i), so a GUID lists both cases there.
                var (start, end) = javaScript ? ("^", "$") : ("\\A", "\\z");
                if (filter.Value is Guid && javaScript)
                    pattern = string.Concat(literal.Select(c => char.IsAsciiLetter(c) ? $"[{c}{char.ToUpperInvariant(c)}]" : c.ToString()));
                pattern = filter.Function switch
                {
                    NativeRecordFunction.Contains => pattern,
                    NativeRecordFunction.StartsWith => start + pattern,
                    NativeRecordFunction.EndsWith => pattern + end,
                    _ => start + pattern + end
                };
                if (filter.Value is Guid && !javaScript) pattern = "(?i)" + pattern;
                if (!negated) return All(Is("$type", "string"), Is("$regex", pattern));
                // A missing, null or non-string value does not match, so its negation is true.
                return Any(Is("$exists", false), All(Is("$exists", true), new JsonObject { ["$not"] = Is("$type", "string") }),
                    All(Is("$type", "string"), new JsonObject { ["$not"] = Is("$regex", pattern) }));
            }
            switch (filter.Value)
            {
                case bool flag:
                    return All(Is("$type", "boolean"), Is(symbol, flag));
                case int or long:
                    var whole = Convert.ToInt64(filter.Value, CultureInfo.InvariantCulture);
                    var terms = new List<JsonNode> { Is("$type", "number"), Is("$mod", new JsonArray(1, 0)), Is(symbol, whole) };
                    if (filter.Value is int) { terms.Add(Is("$gte", int.MinValue)); terms.Add(Is("$lte", int.MaxValue)); }
                    return All(terms.ToArray());
                case double number:
                    return All(Is("$type", "number"), Is(symbol, number));
                default:
                    throw new NotSupportedException("CouchDB has no date type; filter dates after import.");
            }
        }

        private static string EscapeRegex(string literal)
        {
            var escaped = new StringBuilder();
            foreach (var character in literal)
            {
                if ("\\^$.|?*+()[]{}".IndexOf(character) >= 0) escaped.Append('\\');
                escaped.Append(character);
            }
            return escaped.ToString();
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
