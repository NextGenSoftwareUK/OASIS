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
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.Providers.AlgoliaOASIS;

/// <summary>Reads exact public Hacker News story metadata for story IDs supplied by the caller.</summary>
internal sealed class AlgoliaHackerNewsReader : INativeDataImportProvider
{
    private const string Source = "algolia-public-hn-stories";
    private static readonly Uri Origin = new("https://hn.algolia.com/api/v1/");

    public ProviderType NativeDataProviderType => ProviderType.AlgoliaOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        Capture(connection);
        return Origin.AbsoluteUri;
    }

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadStoryAsync(client, settings.StoryIds[0], token);
            return [new NativeDataSource(Source, "Public Hacker News story metadata indexed by Algolia")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the public Hacker News story source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.StoryIds.Length, start + pageSize);
            var records = new List<NativeRecord>(end - start);
            foreach (var id in settings.StoryIds[start..end])
                records.Add(await ReadStoryAsync(client, id, token));

            var next = end < settings.StoryIds.Length ? FormattableString.Invariant($"{settings.Scope}:{end}") : null;
            return new NativeRecordPage(records, next);
        }, cancellationToken);

    private static async Task<NativeRecord> ReadStoryAsync(HttpClient client, long id, CancellationToken token)
    {
        var key = id.ToString(CultureInfo.InvariantCulture);
        using var response = await client.GetAsync("items/" + key, token);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var story = json.RootElement;
        var title = story.GetProperty("title").GetString();
        var published = story.GetProperty("created_at_i").GetInt64();
        if (story.GetProperty("id").GetInt64() != id || story.GetProperty("type").GetString() != "story" ||
            story.GetProperty("parent_id").ValueKind != JsonValueKind.Null || published <= 0 ||
            title is not { Length: > 0 and <= 400 } || title.Any(char.IsControl))
            throw new InvalidDataException("Algolia returned unexpected public story metadata.");

        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = title,
            ["HackerNewsStoryId"] = id,
            ["HackerNewsPostedAtUnix"] = published
        };
        if (story.TryGetProperty("points", out var points) && points.ValueKind == JsonValueKind.Number)
            fields["HackerNewsPoints"] = points.GetInt64();
        return new NativeRecord(Source, key, fields);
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
                MaxResponseContentBufferSize = 512 * 1024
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The public Hacker News story read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or FormatException or HttpRequestException or
            InvalidOperationException or InvalidDataException or JsonException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested public Hacker News story could not be read.");
        }
    }

    private static Selection Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Send one to eight public Hacker News story IDs.");
        connection.RequireOnly("storyIds");
        var raw = connection.Require("storyIds");
        if (raw.Length > 180)
            throw new NativeConnectionRefusedException("Send one to eight public Hacker News story IDs.");
        var entries = raw.Split(',', StringSplitOptions.TrimEntries);
        if (entries.Length is < 1 or > 8)
            throw new NativeConnectionRefusedException("Send one to eight public Hacker News story IDs.");

        var ids = new long[entries.Length];
        for (var index = 0; index < entries.Length; index++)
        {
            if (!long.TryParse(entries[index], NumberStyles.None, CultureInfo.InvariantCulture, out ids[index]) || ids[index] <= 0)
                throw new NativeConnectionRefusedException("Hacker News story IDs must be positive decimal integers.");
        }
        if (ids.Distinct().Count() != ids.Length)
            throw new NativeConnectionRefusedException("Select distinct Hacker News story IDs.");

        Array.Sort(ids);
        var canonical = string.Join(',', ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(canonical)));
        return new Selection(ids, scope);
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Selection(long[] StoryIds, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor is null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset < 1 || offset >= StoryIds.Length)
                throw new ArgumentException("The story cursor does not belong to this selection.");
            return offset;
        }
    }
}
