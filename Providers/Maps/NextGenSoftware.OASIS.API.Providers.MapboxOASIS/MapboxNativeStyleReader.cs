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

namespace NextGenSoftware.OASIS.API.Providers.MapboxOASIS;

/// <summary>Reads inline layers from a caller's Mapbox style JSON export.</summary>
public sealed class MapboxNativeStyleReader : INativeDataQueryProvider
{
    private const string Source = "mapbox-style-layers";

    public ProviderType NativeDataProviderType => ProviderType.MapboxOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => Capture(connection).Identity;

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        Run<IReadOnlyList<NativeDataSource>>(connection, settings =>
        {
            ParseLayers(settings, NativeJsonFile.Decode(settings.Encoded), cancellationToken);
            return [new NativeDataSource(Source, "Inline layers in the Mapbox style export")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        Run(connection, settings =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Mapbox style layer source and a page size from 1 to 1000.");
            var bytes = NativeJsonFile.Decode(settings.Encoded);
            var scope = NativeJsonFile.Scope(settings.Identity, bytes);
            var offset = NativeJsonFile.Offset(continuationToken, scope);
            var records = ParseLayers(settings, bytes, cancellationToken);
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

    private static List<NativeRecord> ParseLayers(Selection settings, byte[] bytes, CancellationToken token)
    {
        using var document = JsonDocument.Parse(bytes);
        var root = document.RootElement;
        if (root.GetProperty("version").GetInt32() != 8)
            throw new InvalidDataException("Mapbox style exports must use style specification version 8.");
        var records = new List<NativeRecord>();
        if (!root.TryGetProperty("layers", out var layers))
            return records;
        if (layers.GetArrayLength() > NativeJsonFile.MaximumRecords)
            throw new InvalidDataException("The style contains too many inline layers.");

        var profiles = new Dictionary<string, Layer>(StringComparer.Ordinal);
        foreach (var layer in layers.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var id = Text(layer, "id") ?? throw new InvalidDataException("A Mapbox style layer requires an ID.");
            var reference = Text(layer, "ref");
            Layer? inherited = null;
            if (reference != null && !profiles.TryGetValue(reference, out inherited))
                throw new InvalidDataException("A legacy layer reference must name an earlier layer in the same style.");
            var type = Text(layer, "type") ?? inherited?.Type
                ?? throw new InvalidDataException("A Mapbox style layer requires a type.");
            var source = Text(layer, "source") ?? inherited?.Source;
            var sourceLayer = Text(layer, "source-layer") ?? inherited?.SourceLayer;
            var minimumZoom = Zoom(layer, "minzoom") ?? inherited?.MinimumZoom;
            var maximumZoom = Zoom(layer, "maxzoom") ?? inherited?.MaximumZoom;
            if (minimumZoom > maximumZoom || !profiles.TryAdd(id, new Layer(type, source, sourceLayer, minimumZoom, maximumZoom)))
                throw new InvalidDataException("Mapbox layer IDs must be unique and zoom ranges must be ordered.");

            var fields = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["name"] = id,
                ["MapboxStyleId"] = settings.StyleId,
                ["MapboxLayerId"] = id,
                ["MapboxLayerType"] = type,
                ["MapboxLayerOrder"] = (long)records.Count
            };
            if (source is not null)
                fields["MapboxLayerSource"] = source;
            if (sourceLayer is not null)
                fields["MapboxSourceLayer"] = sourceLayer;
            if (reference is not null)
                fields["MapboxLayerReference"] = reference;
            if (minimumZoom is { } lower)
                fields["MapboxMinZoom"] = lower;
            if (maximumZoom is { } upper)
                fields["MapboxMaxZoom"] = upper;

            records.Add(new NativeRecord(Source, id, fields));
        }
        return records;
    }

    private static string? Text(JsonElement item, string key)
    {
        if (!item.TryGetProperty(key, out var value))
            return null;
        var text = value.GetString();
        return ValidIdentity(text) ? text : throw new InvalidDataException("A Mapbox layer field is invalid.");
    }

    private static double? Zoom(JsonElement item, string key)
    {
        if (!item.TryGetProperty(key, out var value))
            return null;
        if (!value.TryGetDouble(out var zoom) || !double.IsFinite(zoom) || zoom is < 0 or > 24)
            throw new InvalidDataException("Mapbox zoom values must be between 0 and 24.");
        return zoom;
    }

    private static bool ValidIdentity(string? text) => text is { Length: > 0 and <= 200 }
        && !string.IsNullOrWhiteSpace(text) && !text.Any(char.IsControl);

    private static Selection Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Send a Mapbox style ID and the Base64 style JSON.");
        connection.RequireOnly("styleId", "styleJsonBase64");
        var id = connection.Require("styleId");
        if (!ValidIdentity(id))
            throw new NativeConnectionRefusedException("Send a valid Mapbox style identifier.");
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
            return Task.FromResult(Error<T>("NATIVE_IMPORT_READ_FAILED", "The selected Mapbox style or cursor is invalid."));
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Selection(string StyleId, string Encoded)
    {
        internal string Identity => "mapbox-style:" + Uri.EscapeDataString(StyleId);
    }

    private sealed record Layer(string Type, string? Source, string? SourceLayer, double? MinimumZoom, double? MaximumZoom);
}
