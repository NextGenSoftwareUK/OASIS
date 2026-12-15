#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.GoogleMapsOASIS;

/// <summary>Reads ordered stylers from a caller’s embedded Google Maps style JSON.</summary>
public sealed class GoogleMapsNativeStyleReader : INativeDataQueryProvider
{
    private const string Source = "google-maps-style-stylers";

    public ProviderType NativeDataProviderType => ProviderType.GoogleMapsOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => Capture(connection).Identity;

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        Run<IReadOnlyList<NativeDataSource>>(connection, settings =>
        {
            ParseStylers(settings, NativeJsonFile.Decode(settings.Encoded), cancellationToken);
            return [new NativeDataSource(Source, "Ordered stylers in an embedded Google Maps style")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        Run(connection, settings =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Google Maps style styler source and a page size from 1 to 1000.");
            var bytes = NativeJsonFile.Decode(settings.Encoded);
            var scope = NativeJsonFile.Scope(settings.Identity, bytes);
            var offset = NativeJsonFile.Offset(continuationToken, scope);
            var records = ParseStylers(settings, bytes, cancellationToken);
            if (offset != 0 && offset >= records.Count)
                throw new ArgumentException("The cursor is beyond the end of this style.");
            var end = Math.Min(records.Count, offset + pageSize);
            return new NativeRecordPage(records.GetRange(offset, end - offset),
                end < records.Count ? FormattableString.Invariant($"{scope}:{end}") : null);
        }, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, [new KeyValuePair<string, object>(matchField, matchValue)], fields, limit,
            connection, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
        IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        try
        {
            return QueryNativePredicateRecordsAsync(sourceName, NativeRecordFilter.CaptureEqualities(matches),
                fields, limit, connection, cancellationToken);
        }
        catch (ArgumentException)
        {
            return Task.FromResult(Error<IReadOnlyList<NativeRecord>>("NATIVE_QUERY_INVALID",
                "Select one to eight typed source predicates."));
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        NativeScanQuery.RunAsync(this, sourceName, filters, fields, limit, connection, cancellationToken);

    private static List<NativeRecord> ParseStylers(Selection settings, byte[] bytes, CancellationToken token)
    {
        using var document = JsonDocument.Parse(bytes);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("An embedded Google Maps style must be an array of rules.");
        var records = new List<NativeRecord>();
        var ruleIndex = 0;
        foreach (var rule in document.RootElement.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var feature = Selector(rule, "featureType");
            var element = Selector(rule, "elementType");
            var stylerIndex = 0;
            foreach (var styler in rule.GetProperty("stylers").EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                using var properties = styler.EnumerateObject();
                if (!properties.MoveNext())
                    throw new InvalidDataException("Each Google Maps styler must specify one option.");
                var option = properties.Current;
                if (!ValidIdentity(option.Name) || properties.MoveNext())
                    throw new InvalidDataException("Each Google Maps styler must specify one valid option.");
                if (records.Count == NativeJsonFile.MaximumRecords)
                    throw new InvalidDataException("The style contains too many stylers.");
                var fields = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["name"] = option.Name,
                    ["GoogleMapsStyleId"] = settings.StyleId,
                    ["GoogleMapsFeatureType"] = feature,
                    ["GoogleMapsElementType"] = element,
                    ["GoogleMapsRuleOrder"] = (long)ruleIndex,
                    ["GoogleMapsStylerOrder"] = (long)stylerIndex,
                    ["GoogleMapsStylerName"] = option.Name,
                    ["GoogleMapsStylerValue"] = StylerValue(option.Value)
                };
                var key = FormattableString.Invariant($"{ruleIndex}:{stylerIndex}");
                records.Add(new NativeRecord(Source, key, fields));
                stylerIndex++;
            }
            ruleIndex++;
        }
        return records;
    }

    private static object StylerValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number when value.TryGetDouble(out var number) && double.IsFinite(number) => number,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw new InvalidDataException("A Google Maps styler value must be scalar.")
    };

    private static string Selector(JsonElement rule, string name)
    {
        if (!rule.TryGetProperty(name, out var value))
            return "all";
        var text = value.GetString();
        return ValidIdentity(text) ? text! : throw new InvalidDataException("A Google Maps selector is invalid.");
    }

    private static bool ValidIdentity(string? text) => text is { Length: > 0 and <= 200 }
        && !string.IsNullOrWhiteSpace(text) && !text.Any(char.IsControl);

    private static Selection Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Send a Google Maps style ID and the Base64 style JSON.");
        connection.RequireOnly("styleId", "styleJsonBase64");
        var id = connection.Require("styleId");
        if (!ValidIdentity(id))
            throw new NativeConnectionRefusedException("Send a valid Google Maps style identifier.");
        var encoded = connection.Require("styleJsonBase64");
        NativeJsonFile.ValidateSize(encoded);
        return new Selection(id, encoded);
    }

    private static Task<OASISResult<T>> Run<T>(NativeConnection? connection, Func<Selection, T> read, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(new OASISResult<T>(read(Capture(connection))) { IsLoaded = true });
        }
        catch (NativeConnectionRefusedException error)
        {
            return Task.FromResult(Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message));
        }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or InvalidOperationException or
            JsonException or FormatException or KeyNotFoundException)
        {
            return Task.FromResult(Error<T>("NATIVE_IMPORT_READ_FAILED", "The selected Google Maps style or cursor is invalid."));
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Selection(string StyleId, string Encoded)
    {
        internal string Identity => "google-maps-style:" + Uri.EscapeDataString(StyleId);
    }

}
