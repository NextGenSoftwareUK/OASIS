using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Sandbox;

internal sealed partial class SandboxNativeDemoCatalogue
{
    public string DescribeVirtualQueryConnection(NativeConnection connection) =>
        connection == null ? "sandbox-owned-demo-shop-v1" : throw new ArgumentException("The demo shop uses its owned catalogue.");

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
        string matchField, object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, [new(matchField, matchValue)], fields, limit, connection, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
        IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
        NativeConnection connection = null, CancellationToken cancellationToken = default) =>
        QueryNativePredicateRecordsAsync(sourceName, NativeRecordFilter.CaptureEqualities(matches), fields, limit, connection, cancellationToken);

    public async Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
        NativeConnection connection = null, CancellationToken cancellationToken = default)
    {
        var rows = await MatchRowsAsync(sourceName, filters, limit, connection, cancellationToken);
        if (rows.IsError) return rows;
        var selected = new HashSet<string>(fields, StringComparer.Ordinal);
        return new OASISResult<IReadOnlyList<NativeRecord>>(rows.Result.Select(row =>
            new NativeRecord(row.SourceName, row.NativeKey, row.Fields.Where(field => selected.Contains(field.Key))
                .ToDictionary(field => field.Key, field => field.Value, StringComparer.Ordinal))).ToArray());
    }

    public async Task<OASISResult<IReadOnlyList<NativeProjectionRow>>> QueryNativeProjectionRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<NativeProjectionColumn> columns, int limit,
        NativeConnection connection = null, CancellationToken cancellationToken = default)
    {
        var schema = NativeProjectionColumn.Capture(columns);
        var rows = await MatchRowsAsync(sourceName, filters, limit, connection, cancellationToken);
        if (rows.IsError) return Failure<IReadOnlyList<NativeProjectionRow>>(rows.Message);
        try
        {
            var projected = rows.Result.Select(row => new NativeProjectionRow(sourceName, row.NativeKey,
                schema.Select(column => Project(row, column)).ToArray())).ToArray();
            return NativeProjectionResults.Capture(sourceName, schema, projected, limit, cancellationToken: cancellationToken);
        }
        catch (ArgumentException error)
        {
            return Failure<IReadOnlyList<NativeProjectionRow>>(error.Message);
        }
    }

    private async Task<OASISResult<IReadOnlyList<NativeRecord>>> MatchRowsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, int limit, NativeConnection connection, CancellationToken token)
    {
        if (limit is < 1 or > 200) return Failure<IReadOnlyList<NativeRecord>>("Choose between one and 200 demo records.");
        var captured = NativeRecordFilter.CaptureForProjection(filters);
        // The reviewed demo sources are smaller than one page, so predicates run before the result limit.
        var page = await ReadNativeRecordsAsync(sourceName, null, 100, connection, token);
        if (page.IsError) return Failure<IReadOnlyList<NativeRecord>>(page.Message);
        if (page.Result.ContinuationToken != null)
            return Failure<IReadOnlyList<NativeRecord>>("The reviewed demo source exceeds the approved row bound.");
        return new OASISResult<IReadOnlyList<NativeRecord>>(page.Result.Records
            .Where(row => captured.All(filter => Matches(row, filter)))
            .OrderBy(row => row.NativeKey, StringComparer.Ordinal).Take(limit).ToArray());
    }

    private static bool Matches(NativeRecord row, NativeRecordFilter filter)
    {
        row.Fields.TryGetValue(filter.Field, out var value);
        if (filter.Function is NativeRecordFunction.Contains or NativeRecordFunction.StartsWith or NativeRecordFunction.EndsWith)
        {
            bool matches = value is string matchText && (filter.Function switch
            {
                NativeRecordFunction.Contains => matchText.Contains((string)filter.Value, StringComparison.Ordinal),
                NativeRecordFunction.StartsWith => matchText.StartsWith((string)filter.Value, StringComparison.Ordinal),
                _ => matchText.EndsWith((string)filter.Value, StringComparison.Ordinal)
            });
            return filter.Operator == CosmicQueryComparisonOperator.Equal ? matches : !matches;
        }

        if (filter.Function == NativeRecordFunction.Utf16Length)
            value = value is string lengthText ? (long)lengthText.Length : null;
        value = NormalizeScalarType(value, filter.Value.GetType());
        if (value == null)
            return filter.Value is string && filter.Operator == CosmicQueryComparisonOperator.NotEqual;

        var comparison = value is string left ? string.CompareOrdinal(left, (string)filter.Value)
            : ((IComparable)value).CompareTo(filter.Value);
        return filter.Operator switch
        {
            CosmicQueryComparisonOperator.Equal => comparison == 0,
            CosmicQueryComparisonOperator.NotEqual => comparison != 0,
            CosmicQueryComparisonOperator.GreaterThan => comparison > 0,
            CosmicQueryComparisonOperator.GreaterThanOrEqual => comparison >= 0,
            CosmicQueryComparisonOperator.LessThan => comparison < 0,
            CosmicQueryComparisonOperator.LessThanOrEqual => comparison <= 0,
            _ => false
        };
    }

    private static NativeProjectionCell Project(NativeRecord row, NativeProjectionColumn column)
    {
        bool exists = row.Fields.TryGetValue(column.Field, out var raw);
        var value = NormalizeScalarType(raw, column.InputType);
        if ((raw != null && value == null) || (column.Function == NativeRecordFunction.BooleanTextCase && value is not bool))
            throw new ArgumentException("The mapped demo field does not match its declared CQL scalar type.");
        var result = column.Function switch
        {
            NativeRecordFunction.None => value,
            NativeRecordFunction.Utf16Length => value is string text ? text.Length : (int?)null,
            NativeRecordFunction.TextCoalesce => value ?? column.NullReplacement,
            NativeRecordFunction.BooleanTextCase => value is bool boolean && boolean ? column.WhenTrue : column.WhenFalse,
            NativeRecordFunction.Int32Coalesce => value ?? column.Int32Replacement,
            _ => value is DateTime stamp ? DatePart(stamp, column.Function) : null
        };
        return result != null ? new NativeProjectionCell(NativeProjectionValueState.Present, result)
            : new NativeProjectionCell(!exists ? NativeProjectionValueState.Missing
                : NativeProjectionValueState.Null);
    }

    private static object NormalizeScalarType(object value, Type type) => value switch
    {
        null => null,
        long number when type == typeof(int) && number is >= int.MinValue and <= int.MaxValue => (int)number,
        int number when type == typeof(long) => (long)number,
        decimal number when type == typeof(double) => (double)number,
        string text when type == typeof(DateTime) && DateTime.TryParseExact(text, "O",
            System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var stamp)
            && stamp.Kind == DateTimeKind.Utc => stamp,
        _ => type.IsInstanceOfType(value) ? value : null
    };

    private static int? DatePart(DateTime stamp, NativeRecordFunction function) => function switch
    {
        NativeRecordFunction.UtcYear => stamp.Year,
        NativeRecordFunction.UtcMonth => stamp.Month,
        NativeRecordFunction.UtcDay => stamp.Day,
        NativeRecordFunction.UtcDayOfYear => stamp.DayOfYear,
        NativeRecordFunction.UtcHour => stamp.Hour,
        NativeRecordFunction.UtcMinute => stamp.Minute,
        NativeRecordFunction.UtcSecond => stamp.Second,
        _ => null
    };
}
