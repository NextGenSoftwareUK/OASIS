#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.NativeImport;

/// <summary>
/// Virtual mapping queries for a source whose server cannot filter exactly: the caller's data is read in the same order import
/// pages it, each record is checked against the typed predicates here, and the first <c>limit</c> matches are returned.
/// Nothing is imported or written. The scan is bounded: when the cap is reached before enough matches are found the query
/// fails with NATIVE_QUERY_SCAN_LIMIT rather than answering from part of the data.
/// </summary>
internal static class NativeScanQuery
{
    internal const int MaximumScan = 5000;
    private const int PageSize = 200;

    public static async Task<OASISResult<IReadOnlyList<NativeRecord>>> RunAsync(INativeDataImportProvider reader, string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit, NativeConnection? connection,
        CancellationToken cancellationToken, int maximumScan = MaximumScan)
    {
        string[] requested;
        try
        {
            filters = NativeRecordFilter.Capture(filters);
            if (limit < 1 || limit > 100 || fields == null || fields.Count < 1 || fields.Count > 32) throw new ArgumentException();
            requested = fields.ToArray();
            if (requested.Any(string.IsNullOrWhiteSpace) || requested.Distinct(StringComparer.Ordinal).Count() != requested.Length)
                throw new ArgumentException();
            if (filters.Any(filter => !Supported(filter))) throw new ArgumentException();
        }
        catch (ArgumentException)
        {
            return Error("NATIVE_QUERY_INVALID", "Use one to eight typed predicates, one to 32 fields and a limit up to 100.");
        }

        var matches = new List<NativeRecord>(limit);
        string? token = null;
        var scanned = 0;
        try
        {
            do
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = await reader.ReadNativeRecordsAsync(sourceName, token!, PageSize, connection!, cancellationToken).ConfigureAwait(false);
                if (page.IsError || page.Result == null)
                    return Error(page.ErrorCode == "NATIVE_IMPORT_CONNECTION_REFUSED" || page.ErrorCode == "NATIVE_IMPORT_UNAVAILABLE"
                        ? page.ErrorCode : "NATIVE_QUERY_FAILED", "The native source could not be read.");
                foreach (var record in page.Result.Records)
                {
                    scanned++;
                    if (filters.All(filter => Matches(record, filter)))
                    {
                        matches.Add(new NativeRecord(sourceName, record.NativeKey,
                            requested.ToDictionary(name => name, name => record.Fields.TryGetValue(name, out var value) ? value : null!, StringComparer.Ordinal)));
                        if (matches.Count == limit) return Done(matches);
                    }
                }
                token = page.Result.ContinuationToken;
                if (token != null && scanned >= maximumScan)
                    return Error("NATIVE_QUERY_SCAN_LIMIT", $"{maximumScan} records were read without finding {limit} matches; narrow the source or the predicates.");
            } while (token != null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception cause) when (cause is InvalidOperationException or InvalidDataException or ArgumentException or HttpRequestException or System.Text.Json.JsonException)
        {
            return Error("NATIVE_QUERY_FAILED", "The native query failed.");
        }
        return Done(matches);
    }

    private static OASISResult<IReadOnlyList<NativeRecord>> Done(List<NativeRecord> matches) =>
        new OASISResult<IReadOnlyList<NativeRecord>>(matches.AsReadOnly()) { IsLoaded = true };

    private static OASISResult<IReadOnlyList<NativeRecord>> Error(string code, string message) =>
        new OASISResult<IReadOnlyList<NativeRecord>> { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private static bool Supported(NativeRecordFilter filter) => filter.Function is NativeRecordFunction.None or NativeRecordFunction.Utf16Length
        or NativeRecordFunction.Contains or NativeRecordFunction.StartsWith or NativeRecordFunction.EndsWith;

    /// <summary>One predicate. A missing, null or differently typed field does not satisfy it, so a negation of it is true.</summary>
    internal static bool Matches(NativeRecord record, NativeRecordFilter filter)
    {
        var positive = Satisfies(record.Fields.TryGetValue(filter.Field, out var value) ? value : null, filter);
        return filter.Operator == CosmicQueryComparisonOperator.NotEqual ? !positive : positive;
    }

    private static bool Satisfies(object? value, NativeRecordFilter filter)
    {
        if (value == null) return false;
        switch (filter.Function)
        {
            case NativeRecordFunction.Utf16Length:
                return value is string measured && Compare(measured.Length, (long)filter.Value, Positive(filter.Operator));
            case NativeRecordFunction.Contains:
                return value is string text && text.Contains((string)filter.Value, StringComparison.Ordinal);
            case NativeRecordFunction.StartsWith:
                return value is string head && head.StartsWith((string)filter.Value, StringComparison.Ordinal);
            case NativeRecordFunction.EndsWith:
                return value is string tail && tail.EndsWith((string)filter.Value, StringComparison.Ordinal);
        }

        var op = Positive(filter.Operator);
        switch (filter.Value)
        {
            case string literal:
                return value is string actual && string.Equals(actual, literal, StringComparison.Ordinal);
            case bool flag:
                return value is bool held && held == flag;
            case Guid id:
                return value is Guid guid ? guid == id : value is string asText && Guid.TryParse(asText, out var parsed) && parsed == id;
            case DateTime moment:
                return value switch
                {
                    DateTime stored => Compare(stored.ToUniversalTime().Ticks, moment.Ticks, op),
                    string iso when DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsedTime)
                        => Compare(parsedTime.Ticks, moment.Ticks, op),
                    _ => false
                };
            case int or long:
                return ToDecimal(value) is { } whole && Compare(whole, Convert.ToDecimal(filter.Value, CultureInfo.InvariantCulture), op);
            case double real:
                return value switch
                {
                    double stored => Compare(stored, real, op),
                    float stored => Compare((double)stored, real, op),
                    long or int or decimal or short or byte => Compare(Convert.ToDouble(value, CultureInfo.InvariantCulture), real, op),
                    _ => false
                };
            default:
                return false;
        }
    }

    private static decimal? ToDecimal(object value) => value switch
    {
        int number => number,
        long number => number,
        short number => number,
        byte number => number,
        decimal number => number,
        double number when double.IsFinite(number) && number >= -7.9e27 && number <= 7.9e27 => (decimal)number,
        _ => null
    };

    private static CosmicQueryComparisonOperator Positive(CosmicQueryComparisonOperator op) =>
        op == CosmicQueryComparisonOperator.NotEqual ? CosmicQueryComparisonOperator.Equal : op;

    private static bool Compare<T>(T left, T right, CosmicQueryComparisonOperator op) where T : IComparable<T>
    {
        var order = left.CompareTo(right);
        return op switch
        {
            CosmicQueryComparisonOperator.Equal => order == 0,
            CosmicQueryComparisonOperator.GreaterThan => order > 0,
            CosmicQueryComparisonOperator.GreaterThanOrEqual => order >= 0,
            CosmicQueryComparisonOperator.LessThan => order < 0,
            CosmicQueryComparisonOperator.LessThanOrEqual => order <= 0,
            _ => false
        };
    }
}
