#nullable enable
using System;
using System.Globalization;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.PocketBaseOASIS
{
    /// <summary>Virtual mappings: PocketBase filters the caller's collection before the ordered limit; nothing is imported.</summary>
    public partial class PocketBaseOASIS : INativeDataQueryProvider
    {
        private const long LargestExactNumber = 9007199254740992L;

        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("PocketBase virtual mappings require a named source connection.")
                : DescribeNativeConnection(connection);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
            object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection connection = null!,
            CancellationToken cancellationToken = default) =>
            QueryNativeRecordsAsync(sourceName, new[] { new KeyValuePair<string, object>(matchField, matchValue) },
                fields, limit, connection, cancellationToken);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
            IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null!, CancellationToken cancellationToken = default)
        {
            IReadOnlyList<NativeRecordFilter> filters;
            try { filters = NativeRecordFilter.CaptureEqualities(matches); }
            catch (ArgumentException) { return Task.FromResult(NativeQueryError("NATIVE_QUERY_INVALID", "Select one to eight typed source predicates.")); }
            return QueryNativePredicateRecordsAsync(sourceName, filters, fields, limit, connection, cancellationToken);
        }

        public async Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
            IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null!, CancellationToken cancellationToken = default)
        {
            string[] requested;
            try
            {
                filters = NativeRecordFilter.Capture(filters);
                if (limit < 1 || limit > 100 || fields == null || fields.Count < 1 || fields.Count > 32) throw new ArgumentException();
                requested = fields.ToArray();
                if (requested.Any(string.IsNullOrWhiteSpace) || requested.Distinct(StringComparer.Ordinal).Count() != requested.Length)
                    throw new ArgumentException();
            }
            catch (ArgumentException)
            {
                return NativeQueryError("NATIVE_QUERY_INVALID", "Use one to eight typed predicates, one to 32 fields and a limit up to 100.");
            }

            try
            {
                var target = NativeTarget.Require(connection);
                if (sourceName == null || !target.Allows(sourceName))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "The connection does not admit a collection with that name.");
                using var session = await NativeSession.OpenAsync(target, connection, cancellationToken).ConfigureAwait(false);
                using var collection = await session.GetAsync($"api/collections/{sourceName}", cancellationToken).ConfigureAwait(false);
                var schema = collection.RootElement.GetProperty("fields").EnumerateArray()
                    .ToDictionary(field => field.GetProperty("name").GetString()!, field => field.Clone(), StringComparer.Ordinal);
                if (requested.Any(field => !schema.ContainsKey(field)))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "A selected field is not in the collection.");

                var predicates = new List<string>(filters.Count);
                foreach (var filter in filters)
                {
                    if (!schema.TryGetValue(filter.Field, out var field) || NativePredicate(filter, field) is not { } predicate)
                        return NativeQueryError("NATIVE_QUERY_INVALID",
                            "PocketBase compares text by equality, numbers by order and booleans by equality, against fields of that type.");
                    predicates.Add(predicate);
                }

                var path = $"api/collections/{sourceName}/records?sort=id&skipTotal=1&page=1&perPage={limit}";
                if (predicates.Count > 0) path += "&filter=" + Uri.EscapeDataString(string.Join(" && ", predicates));
                using var answer = await session.GetAsync(path, cancellationToken).ConfigureAwait(false);
                var records = answer.RootElement.GetProperty("items").EnumerateArray()
                    .Select(item => new NativeRecord(sourceName, item.GetProperty("id").GetString()!,
                        requested.ToDictionary(name => name, name => item.TryGetProperty(name, out var value) ? NativeValue(value) : null!,
                            StringComparer.Ordinal)))
                    .ToList();
                return new OASISResult<IReadOnlyList<NativeRecord>>(records.AsReadOnly()) { IsLoaded = true };
            }
            catch (NativeConnectionRefusedException)
            {
                return NativeQueryError("NATIVE_IMPORT_CONNECTION_REFUSED", "The named PocketBase connection cannot be used.");
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                return NativeQueryError("NATIVE_QUERY_FAILED", "The native PocketBase query failed.");
            }
        }

        /// <summary>One filter expression, or null when the field's type cannot carry that comparison exactly.</summary>
        private static string? NativePredicate(NativeRecordFilter filter, JsonElement field)
        {
            if (filter.Function != NativeRecordFunction.None) return null;
            var name = field.GetProperty("name").GetString()!;
            if (!NativeName.IsMatch(name)) return null;
            var type = field.GetProperty("type").GetString();
            var equality = filter.Operator is CosmicQueryComparisonOperator.Equal or CosmicQueryComparisonOperator.NotEqual;
            var symbol = filter.Operator switch
            {
                CosmicQueryComparisonOperator.Equal => "=",
                CosmicQueryComparisonOperator.NotEqual => "!=",
                CosmicQueryComparisonOperator.GreaterThan => ">",
                CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
                CosmicQueryComparisonOperator.LessThan => "<",
                CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
                _ => null
            };
            if (symbol == null) return null;
            var single = !field.TryGetProperty("maxSelect", out var most) || most.GetInt32() <= 1;
            // PocketBase's filter grammar only escapes the quote, so a backslash cannot be written unambiguously.
            string? literal = filter.Value switch
            {
                string text when equality && single && text.Length <= 4096 && !text.Contains('\\')
                    && type is "text" or "email" or "url" or "select" or "relation" or "editor" => "'" + text.Replace("'", "\\'") + "'",
                bool flag when equality && type == "bool" => flag ? "true" : "false",
                int number when type == "number" => number.ToString(CultureInfo.InvariantCulture),
                long number when type == "number" && number >= -LargestExactNumber && number <= LargestExactNumber =>
                    number.ToString(CultureInfo.InvariantCulture),
                double number when type == "number" && double.IsFinite(number) && Math.Abs(number) < 1e15
                    && (number == 0 || Math.Abs(number) >= 1e-4) => number.ToString("0.#################", CultureInfo.InvariantCulture),
                _ => null
            };
            return literal == null ? null : $"{name} {symbol} {literal}";
        }

        private static OASISResult<IReadOnlyList<NativeRecord>> NativeQueryError(string code, string message) =>
            new OASISResult<IReadOnlyList<NativeRecord>> { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
    }
}
