#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using System.Globalization;
using NextGenSoftware.OASIS.Common;


namespace NextGenSoftware.OASIS.API.Providers.SolrOASIS
{
    /// <summary>Virtual mappings: Solr filters the caller's collection by its schema before the unique-key ordered limit.</summary>
    public partial class SolrOASIS : INativeDataQueryProvider
    {
        private static readonly Regex NativeFieldName = new Regex("^[A-Za-z_][A-Za-z0-9_]{0,127}$", RegexOptions.CultureInvariant);

        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("Solr virtual mappings require a named source connection.")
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
            try
            {
                filters = NativeRecordFilter.Capture(filters);
                if (limit < 1 || limit > 100 || fields == null || fields.Count < 1 || fields.Count > 32) throw new ArgumentException();
                requested = fields.ToArray();
                if (requested.Any(field => field == null || !NativeFieldName.IsMatch(field)) ||
                    requested.Distinct(StringComparer.Ordinal).Count() != requested.Length ||
                    filters.Any(filter => !NativeFieldName.IsMatch(filter.Field)))
                    throw new ArgumentException();
            }
            catch (ArgumentException)
            {
                return NativeQueryError("NATIVE_QUERY_INVALID", "Use one to eight typed predicates, one to 32 fields and a limit up to 100.");
            }

            try
            {
                var target = ParseNativeConnection(connection);
                if (!IsImportableCollection(sourceName) || target.Collections.Count > 0 && !target.Collections.Contains(sourceName, StringComparer.Ordinal))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "The connection does not admit a collection with that name.");

                using var schema = await GetNativeAsync(connection!, target.Server, $"solr/{sourceName}/schema/uniquekey?wt=json", cancellationToken);
                var keyField = schema.RootElement.GetProperty("uniqueKey").GetString();
                if (keyField == null || !NativeKeyFieldPattern.IsMatch(keyField))
                    throw new InvalidDataException("The collection reports no usable unique key.");

                var parameters = new StringBuilder();
                void Add(string name, string value) => parameters.Append('&').Append(name).Append('=').Append(Uri.EscapeDataString(value));
                for (var index = 0; index < filters.Count; index++)
                {
                    var filter = filters[index];
                    var kind = await SingleValuedKindAsync(connection!, target.Server, sourceName, filter.Field, cancellationToken);
                    var query = NativeTermQuery(filter, kind, "v" + index);
                    if (query == null)
                        return NativeQueryError("NATIVE_QUERY_INVALID", "Solr compares single-valued indexed strings and booleans by equality " +
                            "and numbers by order; text fields, multi-valued fields and string functions are refused.");
                    if (query.Value.Operand != null) Add("v" + index, query.Value.Operand);
                    if (filter.Operator == CosmicQueryComparisonOperator.NotEqual)
                    {
                        // A document without the field does not match, so its negation is true.
                        Add("q" + index, query.Value.Query);
                        Add("fq", "{!bool filter=*:* must_not=$q" + index + "}");
                    }
                    else Add("fq", query.Value.Query);
                }

                using var answer = await GetNativeAsync(connection!, target.Server,
                    $"solr/{sourceName}/select?q=*:*&wt=json&sort={Uri.EscapeDataString(keyField + " asc")}&rows={limit}" +
                    $"&fl={Uri.EscapeDataString(string.Join(",", requested.Append(keyField).Distinct(StringComparer.Ordinal)))}" +
                    parameters, cancellationToken);
                if (answer.RootElement.TryGetProperty("responseHeader", out var header)
                    && header.TryGetProperty("partialResults", out var partial) && partial.ValueKind != JsonValueKind.False)
                    throw new InvalidDataException("Solr returned partial results.");

                var records = answer.RootElement.GetProperty("response").GetProperty("docs").EnumerateArray().Select(document =>
                {
                    var key = document.GetProperty(keyField);
                    return new NativeRecord(sourceName, key.ValueKind == JsonValueKind.String ? key.GetString()! : key.GetRawText(),
                        requested.ToDictionary(name => name, name => document.TryGetProperty(name, out var value) ? NativeValue(value)! : null!,
                            StringComparer.Ordinal));
                }).ToList();
                return new OASISResult<IReadOnlyList<NativeRecord>>(records.AsReadOnly()) { IsLoaded = true };
            }
            catch (NativeConnectionRefusedException)
            {
                return NativeQueryError("NATIVE_IMPORT_CONNECTION_REFUSED", "The named Solr connection cannot be used.");
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                return NativeQueryError("NATIVE_QUERY_FAILED", "The native Solr query failed.");
            }
        }

        /// <summary>"string", "bool" or "number" for an indexed single-valued field of such a type; otherwise null.</summary>
        private async Task<string?> SingleValuedKindAsync(NativeConnection connection, Uri server, string collection, string field,
            CancellationToken cancellationToken)
        {
            using var described = await GetNativeAsync(connection, server,
                $"solr/{collection}/schema/fields/{field}?wt=json&showDefaults=true&includeDynamic=true", cancellationToken);
            var definition = described.RootElement.GetProperty("field");
            bool Flag(string name) => definition.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
            if (Flag("multiValued") || !Flag("indexed")) return null;
            var typeName = definition.GetProperty("type").GetString()!;
            if (!NativeKeyFieldPattern.IsMatch(typeName)) return null;
            using var type = await GetNativeAsync(connection, server, $"solr/{collection}/schema/fieldtypes/{typeName}?wt=json", cancellationToken);
            var implementation = type.RootElement.GetProperty("fieldType").GetProperty("class").GetString()!;
            return implementation[(implementation.LastIndexOf('.') + 1)..] switch
            {
                "StrField" => "string",
                "BoolField" => "bool",
                "IntPointField" or "LongPointField" or "FloatPointField" or "DoublePointField" => "number",
                _ => null
            };
        }

        private static (string Query, string? Operand)? NativeTermQuery(NativeRecordFilter filter, string? kind, string variable)
        {
            if (filter.Function != NativeRecordFunction.None) return null;
            var equality = filter.Operator is CosmicQueryComparisonOperator.Equal or CosmicQueryComparisonOperator.NotEqual;
            var term = "{!term f=" + filter.Field + " v=$" + variable + "}";
            if (filter.Value is string { Length: > 0 and <= 4096 } text) return kind == "string" && equality ? (term, text) : null;
            if (filter.Value is bool flag) return kind == "bool" && equality ? (term, flag ? "true" : "false") : null;
            var number = filter.Value switch
            {
                int whole => whole.ToString(CultureInfo.InvariantCulture),
                long whole => whole.ToString(CultureInfo.InvariantCulture),
                double real when double.IsFinite(real) => real.ToString("R", CultureInfo.InvariantCulture),
                _ => null
            };
            if (number == null || kind != "number") return null;
            var range = filter.Operator switch
            {
                CosmicQueryComparisonOperator.Equal or CosmicQueryComparisonOperator.NotEqual => $"[{number} TO {number}]",
                CosmicQueryComparisonOperator.GreaterThan => $"{{{number} TO *]",
                CosmicQueryComparisonOperator.GreaterThanOrEqual => $"[{number} TO *]",
                CosmicQueryComparisonOperator.LessThan => $"[* TO {number}}}",
                CosmicQueryComparisonOperator.LessThanOrEqual => $"[* TO {number}]",
                _ => null
            };
            return range == null ? null : (filter.Field + ":" + range, null);
        }

        private static OASISResult<IReadOnlyList<NativeRecord>> NativeQueryError(string code, string message) =>
            new OASISResult<IReadOnlyList<NativeRecord>> { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
    }
}
