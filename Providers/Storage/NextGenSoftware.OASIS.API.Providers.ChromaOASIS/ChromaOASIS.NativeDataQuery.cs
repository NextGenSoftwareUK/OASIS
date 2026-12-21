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


namespace NextGenSoftware.OASIS.API.Providers.ChromaOASIS
{
    /// <summary>Virtual mappings: Chroma filters the caller's metadata in place. Metadata values are scalars, so a comparison
    /// is never ambiguous; items come back in the order import pages them.</summary>
    public partial class ChromaOASIS : INativeDataQueryProvider
    {
        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("Chroma virtual mappings require a named source connection.")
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
            var conditions = new List<object>();
            try
            {
                filters = NativeRecordFilter.Capture(filters);
                if (limit < 1 || limit > 100 || fields == null || fields.Count < 1 || fields.Count > 32) throw new ArgumentException();
                requested = fields.ToArray();
                if (requested.Any(string.IsNullOrWhiteSpace) || requested.Distinct(StringComparer.Ordinal).Count() != requested.Length)
                    throw new ArgumentException();
                foreach (var filter in filters) conditions.Add(NativeCondition(filter) ?? throw new ArgumentException());
            }
            catch (ArgumentException)
            {
                return NativeQueryError("NATIVE_QUERY_INVALID", "Chroma compares metadata text and booleans by equality and numbers by " +
                    "equality or order; not-equal and string functions are refused. Select one to 32 fields and a limit up to 100.");
            }

            try
            {
                var target = ParseNativeConnection(connection);
                if (!IsImportableIndex(sourceName) || target.Indexes.Count > 0 && !target.Indexes.Contains(sourceName, StringComparer.Ordinal))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "The connection does not admit a collection with that name.");
                if (!(await CollectionsAsync(connection!, target.Server, cancellationToken)).TryGetValue(sourceName, out var collectionId))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "The server has no collection with that name.");
                var body = new Dictionary<string, object>
                {
                    ["limit"] = limit, ["include"] = new[] { "metadatas", "documents" },
                    ["where"] = conditions.Count == 1 ? conditions[0] : new Dictionary<string, object> { ["$and"] = conditions }
                };
                using var answer = await SendNativeAsync(connection!, HttpMethod.Post,
                    new Uri(target.Server, $"api/v2/{Scope(connection!)}/collections/{collectionId:D}/get"),
                    new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json"), cancellationToken);
                var ids = answer.RootElement.GetProperty("ids");
                var metadatas = answer.RootElement.GetProperty("metadatas");
                var documents = answer.RootElement.GetProperty("documents");
                var records = new List<NativeRecord>(limit);
                for (var index = 0; index < ids.GetArrayLength(); index++)
                {
                    var values = new Dictionary<string, object?>(StringComparer.Ordinal);
                    if (metadatas[index].ValueKind == JsonValueKind.Object)
                        foreach (var field in metadatas[index].EnumerateObject()) values[field.Name] = NativeValue(field.Value);
                    // Import names the item's text "document", or "chroma:document" when metadata already has that key.
                    values[values.ContainsKey("document") ? "chroma:document" : "document"] = NativeValue(documents[index]);
                    records.Add(new NativeRecord(sourceName, ids[index].GetString()!,
                        requested.ToDictionary(name => name, name => values.TryGetValue(name, out var value) ? value! : null!, StringComparer.Ordinal)));
                }
                return new OASISResult<IReadOnlyList<NativeRecord>>(records.AsReadOnly()) { IsLoaded = true };
            }
            catch (NativeConnectionRefusedException)
            {
                return NativeQueryError("NATIVE_IMPORT_CONNECTION_REFUSED", "The named Chroma connection cannot be used.");
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                return NativeQueryError("NATIVE_QUERY_FAILED", "The native Chroma query failed.");
            }
        }

        /// <summary>One where condition, or null when the comparison is not exact. Chroma matches a metadata key only on items
        /// that have it, so not-equal (which should also match items without it) is refused.</summary>
        private static object? NativeCondition(NativeRecordFilter filter)
        {
            if (filter.Function != NativeRecordFunction.None || filter.Field.StartsWith('$') || filter.Field == "document") return null;
            var equality = filter.Operator == CosmicQueryComparisonOperator.Equal;
            var symbol = filter.Operator switch
            {
                CosmicQueryComparisonOperator.Equal => "$eq",
                CosmicQueryComparisonOperator.GreaterThan => "$gt",
                CosmicQueryComparisonOperator.GreaterThanOrEqual => "$gte",
                CosmicQueryComparisonOperator.LessThan => "$lt",
                CosmicQueryComparisonOperator.LessThanOrEqual => "$lte",
                _ => null
            };
            object? value = filter.Value switch
            {
                string { Length: <= 4096 } text when equality => text,
                bool flag when equality => flag,
                int number => number,
                long number when Math.Abs(number) <= 9007199254740992L => number,
                double number when double.IsFinite(number) => number,
                _ => null
            };
            return symbol == null || value == null
                ? null
                : new Dictionary<string, object> { [filter.Field] = new Dictionary<string, object> { [symbol] = value } };
        }

        private static OASISResult<IReadOnlyList<NativeRecord>> NativeQueryError(string code, string message) =>
            new OASISResult<IReadOnlyList<NativeRecord>> { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
    }
}
