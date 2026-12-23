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

namespace NextGenSoftware.OASIS.API.Providers.HEREMapsOASIS;

/// <summary>Reads declared definitions from a caller’s HERE Style Editor HARP export.</summary>
public sealed class HereNativeStyleReader : INativeDataQueryProvider
{
    private const string Source = "here-harp-style-definitions";

    public ProviderType NativeDataProviderType => ProviderType.HEREMapsOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => Capture(connection).Identity;

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        Run<IReadOnlyList<NativeDataSource>>(connection, settings =>
        {
            ParseDefinitions(settings, NativeJsonFile.Decode(settings.Encoded), cancellationToken);
            return [new NativeDataSource(Source, "Definitions in a HERE Style Editor HARP export")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        Run(connection, settings =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the HERE HARP style definition source and a page size from 1 to 1000.");
            var bytes = NativeJsonFile.Decode(settings.Encoded);
            var scope = NativeJsonFile.Scope(settings.Identity, bytes);
            var offset = NativeJsonFile.Offset(continuationToken, scope);
            var records = ParseDefinitions(settings, bytes, cancellationToken);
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

    private static List<NativeRecord> ParseDefinitions(Selection settings, byte[] bytes, CancellationToken token)
    {
        using var document = JsonDocument.Parse(bytes);
        var root = document.RootElement;
        var definitions = root.GetProperty("definitions");
        if (definitions.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("A HERE HARP style must contain a definitions object.");
        string? baseStyle = null;
        string? scheme = null;
        if (root.TryGetProperty("base", out var baseConfig))
        {
            baseStyle = ReadOptionalText(baseConfig, "style");
            scheme = ReadOptionalText(baseConfig, "scheme");
        }

        var records = new List<NativeRecord>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var definition in definitions.EnumerateObject())
        {
            token.ThrowIfCancellationRequested();
            if (records.Count == NativeJsonFile.MaximumRecords || !ValidIdentity(definition.Name) ||
                !keys.Add(definition.Name))
                throw new InvalidDataException("HERE HARP definition names must be unique and within the record limit.");
            var value = definition.Value;
            var fields = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["name"] = definition.Name,
                ["HEREStyleId"] = settings.StyleId,
                ["HEREDefinitionKey"] = definition.Name,
                ["HEREDefinitionValueType"] = value.ValueKind switch
                {
                    JsonValueKind.True or JsonValueKind.False => "boolean",
                    _ => value.ValueKind.ToString().ToLowerInvariant()
                },
                ["HEREDefinitionValue"] = ProjectValue(value)
            };
            if (baseStyle is not null)
                fields["HEREBaseStyle"] = baseStyle;
            if (scheme is not null)
                fields["HEREBaseScheme"] = scheme;
            records.Add(new NativeRecord(Source, definition.Name, fields));
        }
        return records;
    }

    private static object ProjectValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number when value.TryGetDouble(out var number) && double.IsFinite(number) => number,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => value.Clone()
    };

    private static string? ReadOptionalText(JsonElement item, string key)
    {
        if (!item.TryGetProperty(key, out var value))
            return null;
        var text = value.GetString();
        return ValidIdentity(text) ? text : throw new InvalidDataException("The HERE HARP base style is invalid.");
    }

    private static bool ValidIdentity(string? text) => text is { Length: > 0 and <= 200 }
        && !string.IsNullOrWhiteSpace(text) && !text.Any(char.IsControl);

    private static Selection Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Send a HERE HARP style ID and the Base64 style JSON.");
        connection.RequireOnly("styleId", "styleJsonBase64");
        var id = connection.Require("styleId");
        if (!ValidIdentity(id))
            throw new NativeConnectionRefusedException("Send a valid HERE HARP style identifier.");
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
            return Task.FromResult(Error<T>("NATIVE_IMPORT_READ_FAILED", "The selected HERE HARP style or cursor is invalid."));
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Selection(string StyleId, string Encoded)
    {
        internal string Identity => "here-harp-style:" + Uri.EscapeDataString(StyleId);
    }

}
