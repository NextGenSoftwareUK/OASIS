#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;


namespace NextGenSoftware.OASIS.API.Providers.QdrantOASIS
{
    /// <summary>Virtual mappings: Qdrant filters the caller's payload in place; scroll answers in point id order.</summary>
    public partial class QdrantOASIS : INativeDataQueryProvider
    {
        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("Qdrant virtual mappings require a named source connection.")
                : DescribeNativeConnection(connection)!;

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
            object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
            CancellationToken cancellationToken = default) =>
            QueryNativeRecordsAsync(sourceName, new[] { new KeyValuePair<string, object>(matchField, matchValue) },
                fields, limit, connection, cancellationToken);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
            IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
            NativeConnection? connection = null, CancellationToken cancellationToken = default)
        {
            IReadOnlyList<NativeRecordFilter> filters;
            try { filters = NativeRecordFilter.CaptureEqualities(matches); }
            catch (ArgumentException) { return Task.FromResult(NativeQueryError("NATIVE_QUERY_INVALID", "Select one to eight typed source predicates.")); }
            return QueryNativePredicateRecordsAsync(sourceName, filters, fields, limit, connection, cancellationToken);
        }

        public async Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
            IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
            NativeConnection? connection = null, CancellationToken cancellationToken = default)
        {
            string[] requested;
            var must = new List<object>();
            try
            {
                filters = NativeRecordFilter.Capture(filters);
                if (limit < 1 || limit > 100 || fields == null || fields.Count < 1 || fields.Count > 32) throw new ArgumentException();
                requested = fields.ToArray();
                if (requested.Any(field => string.IsNullOrWhiteSpace(field) || field.Length > 256) ||
                    requested.Distinct(StringComparer.Ordinal).Count() != requested.Length)
                    throw new ArgumentException();
                foreach (var filter in filters) must.Add(NativeCondition(filter) ?? throw new ArgumentException());
            }
            catch (ArgumentException)
            {
                return NativeQueryError("NATIVE_QUERY_INVALID", "Compare payload text and booleans by equality and numbers by order, " +
                    "without string functions or nested paths; select one to 32 fields and a limit up to 100.");
            }

            try
            {
                var target = ParseNativeConnection(connection);
                if (!IsImportableIndex(sourceName) || target.Indexes.Count > 0 && !target.Indexes.Contains(sourceName, StringComparer.Ordinal))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "The connection does not admit a collection with that name.");
                var body = new Dictionary<string, object>
                {
                    ["limit"] = limit, ["with_payload"] = true, ["with_vector"] = false, ["filter"] = new { must }
                };
                using var answer = await SendNativeAsync(connection!, HttpMethod.Post,
                    new Uri(target.Server, $"collections/{sourceName}/points/scroll"),
                    new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json"), cancellationToken);

                var records = new List<NativeRecord>(limit);
                foreach (var point in answer.RootElement.GetProperty("result").GetProperty("points").EnumerateArray())
                {
                    var payload = point.TryGetProperty("payload", out var held) && held.ValueKind == JsonValueKind.Object ? held : default;
                    JsonElement Field(string name) =>
                        payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty(name, out var value) ? value : default;
                    // Qdrant matches any element of an array, so a matched array makes the comparison ambiguous.
                    if (filters.Any(filter => Field(filter.Field).ValueKind == JsonValueKind.Array))
                        return NativeQueryError("NATIVE_QUERY_INVALID", "A filtered field holds arrays in this collection.");
                    records.Add(new NativeRecord(sourceName, PointKey(point.GetProperty("id")), requested.ToDictionary(name => name,
                        name => Field(name).ValueKind == JsonValueKind.Undefined ? null! : NativeValue(Field(name))!, StringComparer.Ordinal)));
                }
                return new OASISResult<IReadOnlyList<NativeRecord>>(records.AsReadOnly()) { IsLoaded = true };
            }
            catch (NativeConnectionRefusedException)
            {
                return NativeQueryError("NATIVE_IMPORT_CONNECTION_REFUSED", "The named Qdrant connection cannot be used.");
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                return NativeQueryError("NATIVE_QUERY_FAILED", "The native Qdrant query failed.");
            }
        }

        /// <summary>One filter condition. A missing, differently typed or multi-valued field does not match, so its
        /// negation is true.</summary>
        private static object? NativeCondition(NativeRecordFilter filter)
        {
            if (filter.Function != NativeRecordFunction.None || filter.Field.IndexOfAny(new[] { '.', '[', ']', '"' }) >= 0) return null;
            var equality = filter.Operator is CosmicQueryComparisonOperator.Equal or CosmicQueryComparisonOperator.NotEqual;
            var key = filter.Field;
            object? condition = filter.Value switch
            {
                string { Length: <= 4096 } text when equality => new { key, match = new { value = text } },
                bool flag when equality => new { key, match = new { value = flag } },
                // A range with equal bounds matches an integer or a float payload, which an integer match would not.
                int or long or double => Range(Convert.ToDouble(filter.Value, CultureInfo.InvariantCulture)),
                _ => null
            };
            object? Range(double number)
            {
                // Qdrant compares ranges as doubles, so only integers a double holds exactly are admitted.
                if (!double.IsFinite(number) || filter.Value is long whole && Math.Abs((decimal)whole) > 9007199254740992m) return null;
                var range = filter.Operator switch
                {
                    CosmicQueryComparisonOperator.Equal or CosmicQueryComparisonOperator.NotEqual =>
                        new Dictionary<string, double> { ["gte"] = number, ["lte"] = number },
                    CosmicQueryComparisonOperator.GreaterThan => new Dictionary<string, double> { ["gt"] = number },
                    CosmicQueryComparisonOperator.GreaterThanOrEqual => new Dictionary<string, double> { ["gte"] = number },
                    CosmicQueryComparisonOperator.LessThan => new Dictionary<string, double> { ["lt"] = number },
                    CosmicQueryComparisonOperator.LessThanOrEqual => new Dictionary<string, double> { ["lte"] = number },
                    _ => null
                };
                return range == null ? null : new { key, range };
            }
            if (condition == null) return null;
            var match = new { must = new object[] { condition, new { key, values_count = new { lte = 1 } } } };
            return filter.Operator == CosmicQueryComparisonOperator.NotEqual ? new { must_not = new object[] { match } } : match;
        }

        private static OASISResult<IReadOnlyList<NativeRecord>> NativeQueryError(string code, string message) =>
            new OASISResult<IReadOnlyList<NativeRecord>> { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
    }
}
