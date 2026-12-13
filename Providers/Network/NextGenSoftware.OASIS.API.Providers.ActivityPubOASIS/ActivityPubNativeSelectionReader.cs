#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http.Headers;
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

namespace NextGenSoftware.OASIS.API.Providers.ActivityPubOASIS;

/// <summary>Selects exact public Mastodon statuses or dispatches to the existing owned account importer.</summary>
public sealed class ActivityPubNativeSelectionReader : INativeDataQueryProvider, IDisposable
{
    private const string Source = "mastodon-public-statuses";
    private readonly ActivityPubOASIS owned = new("https://reader.invalid", "");

    public void Dispose() => owned.Dispose();

    private static bool IsPublicSelection(NativeConnection? connection) =>
        connection?.ContainsKey("publicStatusIds") == true;

    public ProviderType NativeDataProviderType => ProviderType.ActivityPubOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) =>
        IsPublicSelection(connection) ? Capture(connection!).Origin.AbsoluteUri : owned.DescribeNativeConnection(connection);

    public string DescribeVirtualQueryConnection(NativeConnection? connection) =>
        IsPublicSelection(connection) ? DescribeNativeConnection(connection) : owned.DescribeVirtualQueryConnection(connection!);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        !IsPublicSelection(connection) ? owned.ListNativeDataSourcesAsync(connection, cancellationToken) :
        RunAsync<IReadOnlyList<NativeDataSource>>(connection!, async (settings, client, token) =>
        {
            await ReadStatusAsync(client, settings.StatusIds[0], token);
            return [new NativeDataSource(Source, "Public Mastodon status metadata")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        !IsPublicSelection(connection) ? owned.ReadNativeRecordsAsync(sourceName, continuationToken, pageSize,
            connection, cancellationToken) :
        RunAsync(connection!, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the public Mastodon status source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.StatusIds.Length, start + pageSize);
            var records = new List<NativeRecord>(end - start);
            foreach (var id in settings.StatusIds[start..end])
                records.Add(await ReadStatusAsync(client, id, token));

            var next = end < settings.StatusIds.Length ? FormattableString.Invariant($"{settings.Scope}:{end}") : null;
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

    private static async Task<NativeRecord> ReadStatusAsync(HttpClient client, string id, CancellationToken token)
    {
        using var response = await client.GetAsync("api/v1/statuses/" + id, token);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var status = body.RootElement;
        var account = status.GetProperty("account").GetProperty("id").GetString();
        var url = status.GetProperty("url").GetString();
        var language = status.TryGetProperty("language", out var l) ? l.GetString() : null;
        if (status.GetProperty("id").GetString() != id ||
            status.GetProperty("visibility").GetString() != "public" ||
            !ValidId(account, out _) ||
            url is not { Length: > 0 and <= 2048 } || !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo))
            throw new InvalidDataException("The server did not return the selected public Mastodon status.");

        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = "Mastodon status " + id,
            ["MastodonStatusId"] = id,
            ["MastodonAccountId"] = account!,
            ["MastodonCreatedAt"] = status.GetProperty("created_at").GetDateTimeOffset().UtcDateTime,
            ["MastodonStatusUrl"] = url,
            ["MastodonVisibility"] = "public"
        };
        if (language is { Length: > 0 and <= 40 } && language.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '-'))
            fields["MastodonLanguage"] = language;
        return new NativeRecord(Source, id, fields);
    }

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection connection,
        Func<Selection, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = settings.Origin,
                MaxResponseContentBufferSize = 128 * 1024
            };
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The public Mastodon status read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or FormatException or HttpRequestException or
            InvalidOperationException or InvalidDataException or JsonException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The selected public Mastodon status could not be read.");
        }
    }

    private static Selection Capture(NativeConnection connection)
    {
        connection.RequireOnly("instanceUrl", "publicStatusIds");
        if (!Uri.TryCreate(connection.Require("instanceUrl"), UriKind.Absolute, out var origin) ||
            origin.Scheme != Uri.UriSchemeHttps || origin.AbsolutePath != "/" ||
            !string.IsNullOrEmpty(origin.UserInfo) || !string.IsNullOrEmpty(origin.Query) ||
            !string.IsNullOrEmpty(origin.Fragment))
            throw new NativeConnectionRefusedException("Choose the HTTPS origin of the Mastodon instance.");
        var raw = connection.Require("publicStatusIds");
        if (raw.Length > 176)
            throw new NativeConnectionRefusedException("Send one to eight distinct Mastodon status IDs.");
        var entries = raw.Split(',', StringSplitOptions.TrimEntries);
        if (entries.Length is < 1 or > 8)
            throw new NativeConnectionRefusedException("Send one to eight distinct Mastodon status IDs.");
        var ids = new SortedSet<ulong>();
        foreach (var entry in entries)
            if (!ValidId(entry, out var id) || !ids.Add(id))
                throw new NativeConnectionRefusedException("Send one to eight distinct positive Mastodon status IDs.");
        var texts = ids.Select(id => id.ToString(CultureInfo.InvariantCulture)).ToArray();
        var scope = Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(origin.AbsoluteUri + string.Join(',', texts))));
        return new Selection(origin, texts, scope);
    }

    private static bool ValidId(string? value, out ulong numeric) =>
        ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out numeric) && numeric > 0;

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Selection(Uri Origin, string[] StatusIds, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor is null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset < 1 || offset >= StatusIds.Length)
                throw new ArgumentException("The status cursor does not belong to this selection.");
            return offset;
        }
    }
}
