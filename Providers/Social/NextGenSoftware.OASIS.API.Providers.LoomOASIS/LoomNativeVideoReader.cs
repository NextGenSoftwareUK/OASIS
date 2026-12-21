#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.LoomOASIS;

/// <summary>Reads exact public Loom embed metadata for video IDs supplied by the caller.</summary>
public sealed class LoomNativeVideoReader : INativeDataQueryProvider
{
    private const string Source = "loom-public-videos";
    private static readonly Uri Origin = new("https://www.loom.com/");

    public ProviderType NativeDataProviderType => ProviderType.LoomOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        Capture(connection);
        return Origin.AbsoluteUri;
    }

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadVideoAsync(client, settings.VideoIds[0], token);
            return [new NativeDataSource(Source, "Public Loom video metadata")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Loom public video source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.VideoIds.Length, start + pageSize);
            var records = new List<NativeRecord>(end - start);
            foreach (var id in settings.VideoIds[start..end])
                records.Add(await ReadVideoAsync(client, id, token));

            var next = end < settings.VideoIds.Length ? FormattableString.Invariant($"{settings.Scope}:{end}") : null;
            return new NativeRecordPage(records, next);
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

    private static async Task<NativeRecord> ReadVideoAsync(HttpClient client, string id, CancellationToken token)
    {
        var share = Origin.AbsoluteUri + "share/" + id;
        using var response = await client.GetAsync("v1/oembed?url=" + Uri.EscapeDataString(share), token);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var data = body.RootElement;
        var title = data.GetProperty("title").GetString();
        var width = data.GetProperty("width").GetInt32();
        var height = data.GetProperty("height").GetInt32();
        var embedded = data.GetProperty("html").GetString();
        var expected = "src=\"" + Origin.AbsoluteUri + "embed/" + id + "\"";
        if (data.GetProperty("type").GetString() != "video" || data.GetProperty("provider_name").GetString() != "Loom" ||
            data.GetProperty("version").GetString() != "1.0" ||
            data.GetProperty("provider_url").GetString() != "https://www.loom.com" ||
            title is not { Length: > 0 and <= 250 } || title.Any(char.IsControl) ||
            width is < 1 or > 10000 || height is < 1 or > 10000 ||
            embedded is not { Length: > 0 and <= 8192 } || !embedded.Contains(expected, StringComparison.Ordinal))
            throw new InvalidDataException("Loom returned unexpected public video metadata.");

        return new NativeRecord(Source, id, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = title,
            ["LoomVideoId"] = id,
            ["LoomVideoWidth"] = width,
            ["LoomVideoHeight"] = height
        });
    }

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Selection, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = Origin,
                MaxResponseContentBufferSize = 64 * 1024
            };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            return new OASISResult<T>(await read(settings, client, deadline.Token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Loom public video read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or FormatException or HttpRequestException or
            InvalidOperationException or InvalidDataException or JsonException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Loom public video could not be read.");
        }
    }

    private static Selection Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Send one to eight public Loom video IDs.");
        connection.RequireOnly("videoIds");
        var raw = connection.Require("videoIds");
        if (raw.Length > 288)
            throw new NativeConnectionRefusedException("Send one to eight public Loom video IDs.");
        var ids = raw.ToLowerInvariant().Split(',', StringSplitOptions.TrimEntries);
        if (ids.Length is < 1 or > 8 || ids.Any(id => id.Length != 32 || !id.All(Uri.IsHexDigit)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new NativeConnectionRefusedException("Send one to eight distinct 32-character public Loom video IDs.");

        Array.Sort(ids, StringComparer.Ordinal);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(string.Join(',', ids))));
        return new Selection(ids, scope);
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Selection(string[] VideoIds, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor is null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset < 1 || offset >= VideoIds.Length)
                throw new ArgumentException("The video cursor does not belong to this selection.");
            return offset;
        }
    }
}
