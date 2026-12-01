#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS
{
    /// <summary>
    /// Virtual mapping queries over a caller's DynamoDB tables. Typed predicates run in DynamoDB as a filter expression of a
    /// consistent scan; matching items are ordered by their import identity before the limit. A scan examines the whole
    /// table, so tables beyond the scan budget are refused. Ends-with, length and date predicates are refused.
    /// </summary>
    public partial class DynamoDBOASIS : INativeDataQueryProvider
    {
        private const int MaximumNativeQueryBytes = 1024 * 1024;
        private const int MaximumNativeScannedItems = 100_000;

        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("Virtual DynamoDB reads need a named connection.")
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
                if (!target.Allows(sourceName))
                    return NativeQueryError("NATIVE_QUERY_INVALID", "Select an importable table of the connection.");
                var names = new Dictionary<string, string>(StringComparer.Ordinal);
                var values = new Dictionary<string, AttributeValue>(StringComparer.Ordinal);
                var predicates = filters.Select((filter, index) => NativeExpression(filter, index, names, values)).ToList();

                using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                var table = await DescribeNativeTableAsync(client, target, sourceName, cancellationToken).ConfigureAwait(false);
                var keys = table.KeySchema.OrderBy(key => key.KeyType == KeyType.HASH ? 0 : 1).Select(key => key.AttributeName).ToList();
                var wanted = keys.Concat(fields).Distinct(StringComparer.Ordinal).ToList();
                for (var index = 0; index < wanted.Count; index++) names["#p" + index] = wanted[index];

                // Only the first rows in identity order are kept, so memory is bounded by the limit.
                var first = new SortedDictionary<string, Dictionary<string, AttributeValue>>(StringComparer.Ordinal);
                var scanned = 0;
                Dictionary<string, AttributeValue>? start = null;
                do
                {
                    var request = new ScanRequest
                    {
                        TableName = sourceName, ConsistentRead = true,
                        FilterExpression = string.Join(" AND ", predicates),
                        ProjectionExpression = string.Join(", ", Enumerable.Range(0, wanted.Count).Select(index => "#p" + index)),
                        ExpressionAttributeNames = names, ExpressionAttributeValues = values
                    };
                    if (start != null) request.ExclusiveStartKey = start;
                    var page = await client.ScanAsync(request, cancellationToken).ConfigureAwait(false);
                    scanned += page.ScannedCount ?? 0;
                    if (scanned > MaximumNativeScannedItems)
                        return NativeQueryError("NATIVE_QUERY_PAYLOAD_LIMIT", $"The table has more than {MaximumNativeScannedItems} items; import it instead.");
                    foreach (var item in page.Items ?? new List<Dictionary<string, AttributeValue>>())
                    {
                        first[JsonSerializer.Serialize(keys.Select(key => KeyText(item[key])))] = item;
                        if (first.Count > limit) first.Remove(first.Keys.Last());
                    }
                    start = page.LastEvaluatedKey is { Count: > 0 } ? page.LastEvaluatedKey : null;
                } while (start != null);

                var records = new List<NativeRecord>(first.Count);
                long remaining = MaximumNativeQueryBytes;
                foreach (var pair in first)
                {
                    var projected = fields.ToDictionary(field => field,
                        field => pair.Value.TryGetValue(field, out var value) ? NativeValue(value) : null!, StringComparer.Ordinal);
                    remaining -= projected.Values.Sum(value => value is string text ? Encoding.UTF8.GetByteCount(text) : (long)sizeof(long));
                    if (remaining < 0)
                        return NativeQueryError("NATIVE_QUERY_PAYLOAD_LIMIT", "The native DynamoDB projection exceeds the virtual query byte limit.");
                    records.Add(new NativeRecord(sourceName, pair.Key, projected));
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
                return NativeQueryError("NATIVE_QUERY_FAILED", "The native DynamoDB query failed.");
            }
        }

        private static string NativeExpression(NativeRecordFilter filter, int index, Dictionary<string, string> names,
            Dictionary<string, AttributeValue> values)
        {
            var name = "#f" + index;
            var value = ":v" + index;
            var type = ":t" + index;
            names[name] = filter.Field;
            var negated = filter.Operator == CosmicQueryComparisonOperator.NotEqual;
            var symbol = filter.Operator switch
            {
                CosmicQueryComparisonOperator.Equal => "=",
                CosmicQueryComparisonOperator.NotEqual => "<>",
                CosmicQueryComparisonOperator.GreaterThan => ">",
                CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
                CosmicQueryComparisonOperator.LessThan => "<",
                CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
                _ => throw new NotSupportedException("Unknown native comparison.")
            };
            string Typed(string kind)
            {
                values[type] = new AttributeValue { S = kind };
                return $"attribute_type({name}, {type})";
            }
            // A missing or differently typed value does not match, so its negation is true.
            string Negatable(string kind, string match) => negated
                ? $"(attribute_not_exists({name}) OR NOT ({Typed(kind)} AND {match}))" : $"({Typed(kind)} AND {match})";

            if (filter.Function is NativeRecordFunction.EndsWith or NativeRecordFunction.Utf16Length)
                throw new NotSupportedException("DynamoDB cannot filter by a text ending or length.");
            switch (filter.Value)
            {
                case string text when filter.Function != NativeRecordFunction.None:
                    if (text.Length == 0) return negated ? $"(attribute_not_exists({name}) OR NOT {Typed("S")})" : Typed("S");
                    values[value] = new AttributeValue { S = text };
                    return Negatable("S", filter.Function == NativeRecordFunction.Contains
                        ? $"contains({name}, {value})" : $"begins_with({name}, {value})");
                case string text:
                    values[value] = new AttributeValue { S = text };
                    return Negatable("S", $"{name} = {value}");
                case Guid guid:
                    values[value] = new AttributeValue { S = guid.ToString("D") };
                    values[value + "u"] = new AttributeValue { S = guid.ToString("D").ToUpperInvariant() };
                    return Negatable("S", $"{name} IN ({value}, {value}u)");
                case bool flag:
                    values[value] = new AttributeValue { BOOL = flag };
                    return Negatable("BOOL", $"{name} = {value}");
                case int or long or double:
                    values[value] = new AttributeValue { N = Convert.ToString(filter.Value, CultureInfo.InvariantCulture) };
                    var match = $"{name} {(negated ? "=" : symbol)} {value}";
                    if (filter.Value is int && !negated)
                    {
                        values[value + "lo"] = new AttributeValue { N = int.MinValue.ToString(CultureInfo.InvariantCulture) };
                        values[value + "hi"] = new AttributeValue { N = int.MaxValue.ToString(CultureInfo.InvariantCulture) };
                        match += $" AND {name} BETWEEN {value}lo AND {value}hi";
                    }
                    return Negatable("N", match);
                default:
                    throw new NotSupportedException("DynamoDB has no date type; filter dates after import.");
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
