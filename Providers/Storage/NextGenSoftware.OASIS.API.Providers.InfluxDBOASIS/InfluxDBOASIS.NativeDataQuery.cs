#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.InfluxDBOASIS
{
    /// <summary>Virtual mappings: Flux filters the caller's measurement in place after pivoting fields into points, in the
    /// same time-and-tags order import uses, and each point keeps its import identity.</summary>
    public partial class InfluxDBOASIS : INativeDataQueryProvider
    {
        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("InfluxDB virtual mappings require a named source connection.")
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
            try
            {
                filters = NativeRecordFilter.Capture(filters);
                if (limit < 1 || limit > 100 || fields == null || fields.Count < 1 || fields.Count > 32) throw new ArgumentException();
                requested = fields.ToArray();
                if (requested.Any(string.IsNullOrWhiteSpace) || requested.Distinct(StringComparer.Ordinal).Count() != requested.Length)
                    throw new ArgumentException();
                foreach (var filter in filters) predicates.Add(NativePredicate(filter) ?? throw new ArgumentException());
            }
            catch (ArgumentException)
            {
                return NativeQueryError("NATIVE_QUERY_INVALID", "Compare tags, text and booleans by equality and numbers by order " +
                    "(not time or system columns), without string functions; select one to 32 columns and a limit up to 100.");
            }

            try
            {
                var target = NativeTarget.Require(connection);
                if (sourceName == null || !target.Allows(sourceName))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "The connection does not admit a measurement with that name.");
                var tags = (await QueryNativeAsync(target, connection,
                        $"import \"influxdata/influxdb/schema\"\nschema.measurementTagKeys(bucket: {Flux(target.Bucket)}, measurement: {Flux(sourceName)}, start: 0)",
                        cancellationToken).ConfigureAwait(false))
                    .Select(row => (string)row["_value"]).Where(name => !name.StartsWith('_')).OrderBy(name => name, StringComparer.Ordinal).ToList();

                var order = string.Join(", ", new[] { "_time" }.Concat(tags).Select(Flux));
                var query =
                    $"import \"types\"\nfrom(bucket: {Flux(target.Bucket)}) |> range(start: 0, stop: 2262-01-01T00:00:00Z) " +
                    $"|> filter(fn: (r) => r._measurement == {Flux(sourceName)}) " +
                    "|> pivot(rowKey: [\"_time\"], columnKey: [\"_field\"], valueColumn: \"_value\") " +
                    string.Concat(predicates.Select(predicate => $"|> filter(fn: (r) => {predicate}) ")) +
                    $"|> group() |> sort(columns: [{order}]) |> limit(n: {limit})";
                var rows = await QueryNativeAsync(target, connection, query, cancellationToken).ConfigureAwait(false);

                var records = rows.Select(row =>
                {
                    var values = row.Where(field => field.Key is not ("result" or "table" or "_start" or "_stop" or "_measurement" or ""))
                        .ToDictionary(field => field.Key == "_time" ? "time" : field.Key, field => field.Value, StringComparer.Ordinal);
                    var key = JsonSerializer.Serialize(new[] { (string)row["_time"] }.Concat(tags.Where(tag => row.ContainsKey(tag) && row[tag] != null)
                        .Select(tag => tag + "=" + (string)row[tag])).ToArray());
                    return new NativeRecord(sourceName, key,
                        requested.ToDictionary(name => name, name => values.TryGetValue(name, out var value) ? value : null!, StringComparer.Ordinal));
                }).ToList();
                return new OASISResult<IReadOnlyList<NativeRecord>>(records.AsReadOnly()) { IsLoaded = true };
            }
            catch (NativeConnectionRefusedException)
            {
                return NativeQueryError("NATIVE_IMPORT_CONNECTION_REFUSED", "The named InfluxDB connection cannot be used.");
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                return NativeQueryError("NATIVE_QUERY_FAILED", "The native InfluxDB query failed.");
            }
        }

        /// <summary>One Flux condition guarded by the stored type. A missing or differently typed value does not match, so
        /// its negation is true.</summary>
        private static string? NativePredicate(NativeRecordFilter filter)
        {
            if (filter.Function != NativeRecordFunction.None || filter.Field == "time" || filter.Field.StartsWith('_')) return null;
            var negated = filter.Operator == CosmicQueryComparisonOperator.NotEqual;
            var equality = negated || filter.Operator == CosmicQueryComparisonOperator.Equal;
            var symbol = filter.Operator switch
            {
                CosmicQueryComparisonOperator.Equal or CosmicQueryComparisonOperator.NotEqual => "==",
                CosmicQueryComparisonOperator.GreaterThan => ">",
                CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
                CosmicQueryComparisonOperator.LessThan => "<",
                CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
                _ => null
            };
            if (symbol == null) return null;
            var column = "r[" + Flux(filter.Field) + "]";
            string Is(string type) => $"types.isType(v: {column}, type: \"{type}\")";
            string? match = filter.Value switch
            {
                string { Length: <= 4096 } text when equality => $"{Is("string")} and string(v: {column}) == {Flux(text)}",
                bool flag when equality => $"{Is("bool")} and bool(v: {column}) == {(flag ? "true" : "false")}",
                // Compared as floats, so only integers a double holds exactly are admitted.
                int or long or double => Number(Convert.ToDouble(filter.Value, CultureInfo.InvariantCulture)),
                _ => null
            };
            string? Number(double number)
            {
                if (!double.IsFinite(number) || Math.Abs(number) >= 1e15 || number != 0 && Math.Abs(number) < 1e-6) return null;
                var literal = number.ToString("0.0#####################", CultureInfo.InvariantCulture);
                return $"({Is("float")} or {Is("int")} or {Is("uint")}) and float(v: {column}) {symbol} {literal}";
            }
            if (match == null) return null;
            var present = $"(exists {column} and {match})";
            return negated ? "not " + present : present;
        }

        private static OASISResult<IReadOnlyList<NativeRecord>> NativeQueryError(string code, string message) =>
            new OASISResult<IReadOnlyList<NativeRecord>> { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
    }
}
