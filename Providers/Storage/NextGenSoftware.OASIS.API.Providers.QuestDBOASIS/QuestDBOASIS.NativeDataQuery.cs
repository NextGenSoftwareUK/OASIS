#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.QuestDBOASIS
{
    /// <summary>Virtual mappings: QuestDB filters the caller's table in place, in table (designated timestamp) order, and each
    /// row keeps the identity import gives it.</summary>
    public partial class QuestDBOASIS : INativeDataQueryProvider
    {
        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("QuestDB virtual mappings require a named source connection.")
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
                return NativeQueryError("NATIVE_QUERY_INVALID", "Use one to eight typed predicates, one to 32 columns and a limit up to 100.");
            }

            try
            {
                var target = NativeTarget.Require(connection);
                if (sourceName == null || !target.Allows(sourceName))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "The connection does not admit a table with that name.");
                using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                using var described = await QueryNativeAsync(client,
                    $"SELECT \"column\", upsertKey, type FROM table_columns('{sourceName}')", cancellationToken).ConfigureAwait(false);
                var columns = described.RootElement.GetProperty("dataset").EnumerateArray()
                    .Select(row => (Name: row[0].GetString()!, Key: row[1].ValueKind == JsonValueKind.True,
                        Type: row[2].GetString()!.ToUpperInvariant())).ToList();
                if (requested.Any(field => columns.All(column => column.Name != field)))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "A selected column is not in the table.");

                var predicates = new List<string>(filters.Count);
                foreach (var filter in filters)
                {
                    var column = columns.FirstOrDefault(candidate => candidate.Name == filter.Field);
                    if (column.Name == null || NativePredicate(filter, column.Name, column.Type) is not { } predicate)
                        return NativeQueryError("NATIVE_QUERY_INVALID", "QuestDB compares text and booleans by equality and numbers " +
                            "by order, against columns of that type; string functions are refused.");
                    predicates.Add(predicate);
                }

                // Every column is read: a table without upsert keys identifies a row by the hash of all its values.
                using var answer = await QueryNativeAsync(client,
                    $"SELECT * FROM '{sourceName}' WHERE {string.Join(" AND ", predicates)} LIMIT {limit}", cancellationToken)
                    .ConfigureAwait(false);
                var shape = answer.RootElement.GetProperty("columns").EnumerateArray()
                    .Select(column => (Name: column.GetProperty("name").GetString()!, Type: column.GetProperty("type").GetString()!.ToUpperInvariant()))
                    .ToList();
                var keys = columns.Where(column => column.Key).Select(column => column.Name).ToArray();
                var records = answer.RootElement.GetProperty("dataset").EnumerateArray().Select(row =>
                {
                    var values = new Dictionary<string, object>(StringComparer.Ordinal);
                    for (var index = 0; index < shape.Count; index++) values[shape[index].Name] = NativeCell(row[index], shape[index].Type);
                    return new NativeRecord(sourceName, Identity(values, keys),
                        requested.ToDictionary(name => name, name => values[name], StringComparer.Ordinal));
                }).ToList();
                return new OASISResult<IReadOnlyList<NativeRecord>>(records.AsReadOnly()) { IsLoaded = true };
            }
            catch (NativeConnectionRefusedException)
            {
                return NativeQueryError("NATIVE_IMPORT_CONNECTION_REFUSED", "The named QuestDB connection cannot be used.");
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                return NativeQueryError("NATIVE_QUERY_FAILED", "The native QuestDB query failed.");
            }
        }

        /// <summary>One condition with its literal written into the statement (the REST API takes no parameters).</summary>
        private static string? NativePredicate(NativeRecordFilter filter, string column, string type)
        {
            if (filter.Function != NativeRecordFunction.None || !NativeName.IsMatch(column)) return null;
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
            var numeric = type is "BYTE" or "SHORT" or "INT" or "LONG" or "DOUBLE";
            var literal = filter.Value switch
            {
                // A quote is the only character that needs doubling inside a QuestDB string literal.
                string text when equality && type is "STRING" or "SYMBOL" or "VARCHAR" && text.Length <= 4096 && text.IndexOf('\0') < 0
                    => "'" + text.Replace("'", "''") + "'",
                bool flag when equality && type == "BOOLEAN" => flag ? "true" : "false",
                int number when numeric => number.ToString(CultureInfo.InvariantCulture),
                long number when numeric && number != long.MinValue => number.ToString(CultureInfo.InvariantCulture),
                double number when type == "DOUBLE" && double.IsFinite(number) => number.ToString("R", CultureInfo.InvariantCulture),
                _ => null
            };
            return symbol == null || literal == null ? null : $"\"{column}\" {symbol} {literal}";
        }

        private static OASISResult<IReadOnlyList<NativeRecord>> NativeQueryError(string code, string message) =>
            new OASISResult<IReadOnlyList<NativeRecord>> { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
    }
}
