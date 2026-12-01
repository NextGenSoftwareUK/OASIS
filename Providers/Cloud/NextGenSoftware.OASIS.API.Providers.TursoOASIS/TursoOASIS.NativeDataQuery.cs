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

namespace NextGenSoftware.OASIS.API.Providers.TursoOASIS
{
    /// <summary>
    /// Virtual mapping queries over the caller's Turso (libSQL) tables. Typed predicates run in the server before the
    /// primary-key ordered limit; rows keep the identity and values native import gives them. Date and string-length
    /// predicates are refused: SQLite has neither as a column type or a matching function.
    /// </summary>
    public partial class TursoOASIS : INativeDataQueryProvider
    {
        private const int MaximumNativeQueryBytes = 1024 * 1024;

        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("Virtual Turso reads need a named connection.")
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
                return NativeQueryError("NATIVE_QUERY_INVALID", "Select a table, one to eight typed matches, fields and a row limit.");
            filters = NativeRecordFilter.Capture(filters);
            fields = fields.ToArray();
            try
            {
                var target = NativeTarget.Require(connection);
                if (!(await NativeTableNamesAsync(target, connection, cancellationToken).ConfigureAwait(false)).Contains(sourceName))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "Select a table of the connection's database.");
                var keys = await NativeKeyColumnsAsync(target, connection, sourceName, cancellationToken).ConfigureAwait(false);
                if (keys.Count == 0) return NativeQueryError("NATIVE_QUERY_INVALID", "Select a table with a primary key.");
                var (_, described) = await QueryNativeAsync(target, connection, "SELECT name FROM pragma_table_info(?)",
                    new List<NativeCell> { new NativeCell { type = "text", value = sourceName } }, cancellationToken).ConfigureAwait(false);
                var known = new HashSet<string>(described.Select(row => row[0].value!), StringComparer.Ordinal);
                // SQLite reads an unknown quoted name as a string, so every name is checked first.
                if (filters.Any(filter => !known.Contains(filter.Field)) || fields.Any(field => !known.Contains(field)))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "The filter and projection must select named table columns.");

                var arguments = new List<NativeCell>();
                var predicates = filters.Select(filter => NativePredicate(filter, arguments)).ToList();
                var selected = keys.Concat(fields).Distinct(StringComparer.Ordinal).ToList();
                var sql = $"SELECT {string.Join(", ", selected.Select(Quote))} FROM {Quote(sourceName)} " +
                    $"WHERE {string.Join(" AND ", predicates)} ORDER BY {string.Join(", ", keys.Select(Quote))} LIMIT {limit}";
                var (_, rows) = await QueryNativeAsync(target, connection, sql, arguments, cancellationToken).ConfigureAwait(false);

                var records = new List<NativeRecord>(limit);
                long remaining = MaximumNativeQueryBytes;
                foreach (var row in rows)
                {
                    var identity = JsonSerializer.Serialize(keys.Select(key => row[selected.IndexOf(key)])
                        .Select(cell => cell.value ?? cell.base64).ToArray());
                    var projected = fields.ToDictionary(field => field, field => NativeValue(row[selected.IndexOf(field)]), StringComparer.Ordinal);
                    remaining -= projected.Values.Sum(value => value is string text ? Encoding.UTF8.GetByteCount(text) : (long)sizeof(long));
                    if (remaining < 0)
                        return NativeQueryError("NATIVE_QUERY_PAYLOAD_LIMIT", "The native Turso projection exceeds the virtual query byte limit.");
                    records.Add(new NativeRecord(sourceName, identity, projected));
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
                return NativeQueryError("NATIVE_QUERY_FAILED", "The native Turso query failed.");
            }
        }

        private static string NativePredicate(NativeRecordFilter filter, List<NativeCell> arguments)
        {
            var name = Quote(filter.Field);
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
            // SQLite orders values of different storage types against each other, so every comparison is guarded by typeof.
            // A missing value does not match, so its negation is true; IFNULL keeps NULL from being "unknown".
            string Match(string match) => negated ? $"NOT IFNULL(({match}), 0)" : $"({match})";
            string Add(string type, string value)
            {
                arguments.Add(new NativeCell { type = type, value = value });
                return "?";
            }
            var isText = $"typeof({name}) = 'text'";
            var isNumber = $"typeof({name}) IN ('integer', 'real')";

            if (filter.Function == NativeRecordFunction.Utf16Length)
                throw new ArgumentException("Turso cannot evaluate string length as virtual queries define it.");
            if (filter.Function != NativeRecordFunction.None)
            {
                var literal = (string)filter.Value;
                if (literal.Length == 0) return Match(isText);
                var test = filter.Function switch
                {
                    NativeRecordFunction.Contains => $"instr({name}, {Add("text", literal)}) > 0",
                    NativeRecordFunction.StartsWith => $"substr({name}, 1, length({Add("text", literal)})) = {Add("text", literal)} COLLATE BINARY",
                    NativeRecordFunction.EndsWith => $"substr({name}, -length({Add("text", literal)})) = {Add("text", literal)} COLLATE BINARY",
                    _ => throw new ArgumentException("Unsupported native predicate function.")
                };
                return Match($"{isText} AND {test}");
            }

            var invariant = CultureInfo.InvariantCulture;
            return filter.Value switch
            {
                string value => Match($"{isText} AND {name} {symbol} {Add("text", value)} COLLATE BINARY"),
                // Import reads no boolean from SQLite, so no stored value equals one.
                bool => negated ? "1 = 1" : "1 = 0",
                Guid value => Match($"{isText} AND lower({name}) {symbol} {Add("text", value.ToString("D"))}"),
                int value => Match($"{isNumber} AND {name} BETWEEN -2147483648 AND 2147483647 AND {name} {symbol} {Add("integer", value.ToString(invariant))}"),
                long value => Match($"{isNumber} AND {name} {symbol} {Add("integer", value.ToString(invariant))}"),
                double value => Match($"{isNumber} AND {name} {symbol} {Add("float", value.ToString("R", invariant))}"),
                DateTime => throw new ArgumentException("SQLite columns carry no date type, so dates cannot be compared."),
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
