using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.WRLD3DOASIS;

/// <summary>Reads the native WRLD GeoJSON export of one caller-selected indoor level.</summary>
public sealed class WrldNativeFloorReader : INativeDataQueryProvider
{
    private const int MaxFileBytes = 512 * 1024;
    private const int MaxFeatures = 5000;
    private const string Source = "wrld-floor-features";

    public ProviderType NativeDataProviderType => ProviderType.WRLD3DOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => Capture(connection).Identity;

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        Run<IReadOnlyList<NativeDataSource>>(connection, selection =>
        {
            ReadFloor(selection, cancellationToken);
            return [new NativeDataSource(Source, "Features in the selected WRLD indoor floor")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        Run(connection, selection =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the WRLD floor source and a page size from 1 to 1000.");
            var bytes = Decode(selection);
            var scope = CursorScope(selection, bytes);
            var offset = Offset(continuationToken, scope);
            var records = ParseFloor(selection, bytes, cancellationToken);
            if (offset != 0 && offset >= records.Count)
                throw new ArgumentException("The cursor is beyond the end of this floor.");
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

    private static List<NativeRecord> ReadFloor(Selection selection, CancellationToken cancellationToken) =>
        ParseFloor(selection, Decode(selection), cancellationToken);

    private static List<NativeRecord> ParseFloor(Selection selection, byte[] bytes, CancellationToken token)
    {
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
        var root = document.RootElement;
        var features = root.GetProperty("features");
        if (root.GetProperty("type").GetString() != "FeatureCollection" || features.GetArrayLength() > MaxFeatures)
            throw new InvalidDataException("Supply a WRLD GeoJSON FeatureCollection within the feature limit.");

        var records = new List<NativeRecord>(features.GetArrayLength());
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var feature in features.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var properties = feature.GetProperty("properties");
            var id = FeatureId(properties.GetProperty("id"));
            var type = ReadId(properties.GetProperty("type").GetString(), "WRLD feature type");
            var geometry = feature.GetProperty("geometry");
            if (feature.GetProperty("type").GetString() != "Feature" || !ids.Add(id) ||
                geometry.GetProperty("type").GetString() != "Polygon")
                throw new InvalidDataException("WRLD floor features must have unique IDs and Polygon geometry.");

            ValidatePolygon(geometry.GetProperty("coordinates"), token);
            var fields = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["WrldBuildingId"] = selection.BuildingId,
                ["WrldLevelId"] = selection.LevelId,
                ["WrldFeatureId"] = id,
                ["WrldFeatureType"] = type,
                ["WrldGeometry"] = geometry.Clone()
            };
            if (properties.TryGetProperty("name", out var name) && name.ValueKind != JsonValueKind.Null)
                fields["name"] = ReadId(name.GetString(), "WRLD feature name");
            else
                fields["name"] = type + " " + id;
            if (properties.TryGetProperty("highlight", out var highlight) && highlight.ValueKind != JsonValueKind.Null)
                fields["WrldHighlight"] = highlight.GetBoolean();
            records.Add(new NativeRecord(Source, id, fields));
        }
        return records;
    }

    private static void ValidatePolygon(JsonElement rings, CancellationToken token)
    {
        if (rings.GetArrayLength() == 0)
            throw new InvalidDataException("A WRLD Polygon requires at least one ring.");
        foreach (var ring in rings.EnumerateArray())
        {
            if (ring.GetArrayLength() < 4)
                throw new InvalidDataException("A WRLD Polygon ring requires at least four positions.");
            foreach (var position in ring.EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                if (position.GetArrayLength() is < 2 or > 3 ||
                    !position[0].TryGetDouble(out var longitude) || longitude is < -180 or > 180 ||
                    !position[1].TryGetDouble(out var latitude) || latitude is < -90 or > 90 ||
                    position.GetArrayLength() == 3 && (!position[2].TryGetDouble(out var altitude) || !double.IsFinite(altitude)))
                    throw new InvalidDataException("WRLD Polygon coordinates must use WGS84 longitude and latitude.");
            }

            var first = ring[0];
            var last = ring[ring.GetArrayLength() - 1];
            if (first.GetArrayLength() != last.GetArrayLength() ||
                !first.EnumerateArray().Select(value => value.GetDouble()).SequenceEqual(last.EnumerateArray().Select(value => value.GetDouble())))
                throw new InvalidDataException("WRLD Polygon rings must be closed.");
        }
    }

    private static string FeatureId(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => ReadId(value.GetString(), "WRLD feature ID"),
        JsonValueKind.Number when value.TryGetInt64(out var id) => id.ToString(CultureInfo.InvariantCulture),
        _ => throw new InvalidDataException("A WRLD feature requires a text or integer identifier.")
    };

    private static bool IsValidId(string? value) => value is { Length: > 0 and <= 200 } &&
        !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);

    private static string ReadId(string? value, string label) => IsValidId(value)
        ? value! : throw new InvalidDataException(label + " is invalid.");

    private static Selection Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Send the WRLD building ID, level ID and Base64 floor GeoJSON.");
        connection.RequireOnly("buildingId", "levelId", "floorGeoJsonBase64");
        var building = connection.Require("buildingId");
        var level = connection.Require("levelId");
        if (!IsValidId(building) || !IsValidId(level))
            throw new NativeConnectionRefusedException("Send valid WRLD building and level IDs.");
        var encoded = connection.Require("floorGeoJsonBase64");
        if (encoded.Length > (MaxFileBytes + 2) / 3 * 4)
            throw new NativeConnectionRefusedException("The encoded WRLD floor exceeds the 512 KiB file limit.");
        return new Selection(building, level, encoded);
    }

    private static byte[] Decode(Selection selection)
    {
        var bytes = Convert.FromBase64String(selection.Encoded);
        if (bytes.Length is 0 or > MaxFileBytes)
            throw new InvalidDataException("The WRLD floor must contain up to 512 KiB of GeoJSON.");
        return bytes;
    }

    private static string CursorScope(Selection selection, byte[] bytes)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(System.Text.Encoding.UTF8.GetBytes(selection.Identity));
        hash.AppendData(bytes);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static int Offset(string? cursor, string scope)
    {
        if (cursor is null)
            return 0;
        if (cursor.Length is < 66 or > 69 || !cursor.StartsWith(scope + ":", StringComparison.Ordinal) ||
            !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
            offset <= 0 || offset >= MaxFeatures)
            throw new ArgumentException("The WRLD cursor belongs to another floor or export.");
        return offset;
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
            return Task.FromResult(Error<T>("NATIVE_IMPORT_READ_FAILED", "The selected WRLD floor file or cursor is invalid."));
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Selection(string BuildingId, string LevelId, string Encoded)
    {
        internal string Identity => "wrld-floor:" + Uri.EscapeDataString(BuildingId) + "/" + Uri.EscapeDataString(LevelId);
    }
}
