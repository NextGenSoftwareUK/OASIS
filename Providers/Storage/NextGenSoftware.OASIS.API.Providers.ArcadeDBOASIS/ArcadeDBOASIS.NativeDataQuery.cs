#nullable enable
using System;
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

namespace NextGenSoftware.OASIS.API.Providers.ArcadeDBOASIS
{
    /// <summary>Virtual mappings: ArcadeDB filters the caller's type before the RID-ordered limit; nothing is imported.</summary>
    public partial class ArcadeDBOASIS : INativeDataQueryProvider
    {
        private static readonly Regex NativeField = new Regex("^[A-Za-z_][A-Za-z0-9_]{0,127}$", RegexOptions.CultureInvariant);

        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("ArcadeDB virtual mappings require a named source connection.")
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
            var predicates = new List<string>();
            var parameters = new Dictionary<string, object>(StringComparer.Ordinal);
            try
            {
                filters = NativeRecordFilter.Capture(filters);
                if (limit < 1 || limit > 100 || fields == null || fields.Count < 1 || fields.Count > 32) throw new ArgumentException();
                requested = fields.ToArray();
                if (requested.Any(field => field == null || !NativeField.IsMatch(field)) ||
                    requested.Distinct(StringComparer.Ordinal).Count() != requested.Length)
                    throw new ArgumentException();
                foreach (var filter in filters)
                {
                    var name = "p" + predicates.Count;
                    predicates.Add(NativePredicate(filter, name) ?? throw new ArgumentException());
                    parameters[name] = filter.Value;
                }
            }
            catch (ArgumentException)
            {
                return NativeQueryError("NATIVE_QUERY_INVALID",
                    "Compare text and booleans by equality and numbers by order; select one to 32 fields and a limit up to 100.");
            }

            try
            {
                var target = NativeTarget.Require(connection);
                if (sourceName == null || !target.Allows(sourceName))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "The connection does not admit a type with that name.");
                var sql = $"SELECT FROM `{sourceName}` WHERE @type = '{sourceName}'" +
                    string.Concat(predicates.Select(predicate => " AND " + predicate)) + $" ORDER BY @rid LIMIT {limit}";
                using var answer = await QueryNativeAsync(target, connection, sql, cancellationToken, parameters).ConfigureAwait(false);
                var records = answer.RootElement.GetProperty("result").EnumerateArray()
                    .Select(row => new NativeRecord(sourceName, row.GetProperty("@rid").GetString()!,
                        requested.ToDictionary(name => name, name => row.TryGetProperty(name, out var value) ? NativeValue(value) : null!,
                            StringComparer.Ordinal)))
                    .ToList();
                return new OASISResult<IReadOnlyList<NativeRecord>>(records.AsReadOnly()) { IsLoaded = true };
            }
            catch (NativeConnectionRefusedException)
            {
                return NativeQueryError("NATIVE_IMPORT_CONNECTION_REFUSED", "The named ArcadeDB connection cannot be used.");
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                return NativeQueryError("NATIVE_QUERY_FAILED", "The native ArcadeDB query failed.");
            }
        }

        /// <summary>ArcadeDB converts between types when comparing, so every comparison is guarded by the stored type.
        /// A missing or differently typed value does not match, so its negation is true.</summary>
        private static string? NativePredicate(NativeRecordFilter filter, string parameter)
        {
            if (filter.Function != NativeRecordFunction.None || !NativeField.IsMatch(filter.Field)) return null;
            var negated = filter.Operator == CosmicQueryComparisonOperator.NotEqual;
            var equality = negated || filter.Operator == CosmicQueryComparisonOperator.Equal;
            var symbol = filter.Operator switch
            {
                CosmicQueryComparisonOperator.Equal or CosmicQueryComparisonOperator.NotEqual => "=",
                CosmicQueryComparisonOperator.GreaterThan => ">",
                CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
                CosmicQueryComparisonOperator.LessThan => "<",
                CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
                _ => null
            };
            var types = filter.Value switch
            {
                string { Length: <= 4096 } when equality => "'STRING'",
                bool when equality => "'BOOLEAN'",
                int or long or double => "'BYTE','SHORT','INTEGER','LONG','FLOAT','DOUBLE','DECIMAL'",
                _ => null
            };
            if (symbol == null || types == null) return null;
            var field = "`" + filter.Field + "`";
            var match = $"({field} IS NOT NULL AND {field}.type() IN [{types}] AND {field} {symbol} :{parameter})";
            return negated ? "NOT " + match : match;
        }

        private static OASISResult<IReadOnlyList<NativeRecord>> NativeQueryError(string code, string message) =>
            new OASISResult<IReadOnlyList<NativeRecord>> { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
    }
}
