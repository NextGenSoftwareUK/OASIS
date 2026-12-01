#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.NativeImport;

/// <summary>
/// Native data import shared by the Elasticsearch and OpenSearch providers (compiled into each): indices are sources and
/// documents are records keyed by _id. Only read requests are sent to the caller's server.
/// Elasticsearch pages a point in time by _shard_doc; OpenSearch pages by _id.
/// </summary>
internal sealed class SearchIndexNativeReader
{
    private const int MaximumPage = 500;
    private const int MaximumResponseBytes = 16 * 1024 * 1024;
    private const string KeepAlive = "5m";
    private static readonly string[] Settings = { "url", "username", "password", "apiKey", "indices" };
    private static readonly Regex IndexName = new("^[a-z0-9][a-z0-9._-]{0,254}$", RegexOptions.CultureInvariant);

    private readonly string _product;
    private readonly bool _pointInTime;

    public SearchIndexNativeReader(string product, bool pointInTime)
    {
        _product = product;
        _pointInTime = pointInTime;
    }

    public string Describe(NativeConnection? connection) =>
        connection == null ? null! : _product.ToLowerInvariant() + "://" + Parse(connection).Server.Authority.ToLowerInvariant();

    public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListAsync(NativeConnection? connection, CancellationToken cancellationToken)
    {
        var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
        try
        {
            var target = Parse(connection);
            using var listed = await SendAsync(target, connection!, HttpMethod.Get, "_cat/indices?format=json&h=index,docs.count", null, cancellationToken)
                .ConfigureAwait(false);
            result.Result = listed.RootElement.EnumerateArray()
                .Select(row => (Name: row.GetProperty("index").GetString()!,
                    Count: row.TryGetProperty("docs.count", out var count) && long.TryParse(count.GetString(), out var parsed) ? parsed : (long?)null))
                .Where(index => target.Allows(index.Name)).OrderBy(index => index.Name, StringComparer.Ordinal)
                .Select(index => new NativeDataSource(index.Name, "index", index.Count)).ToList();
            result.Message = $"{result.Result.Count} {_product} indices.";
        }
        catch (Exception cause) when (IsFailure(cause, cancellationToken))
        {
            Fail(result, connection, cause, $"Listing {_product} indices failed", "NATIVE_IMPORT_LIST_FAILED");
        }
        return result;
    }

    public async Task<OASISResult<NativeRecordPage>> ReadAsync(string sourceName, string? continuationToken, int pageSize,
        NativeConnection? connection, CancellationToken cancellationToken)
    {
        var result = new OASISResult<NativeRecordPage>();
        try
        {
            if (pageSize < 1) throw new ArgumentException("Page size must be at least 1.");
            var target = Parse(connection);
            if (sourceName == null || !target.Allows(sourceName))
                throw new ArgumentException($"'{sourceName}' is not an importable index of this connection.");
            var limit = Math.Min(pageSize, MaximumPage);
            // One extra hit says whether another page follows.
            var body = new Dictionary<string, object> { ["size"] = limit + 1, ["track_total_hits"] = false };
            string path;
            string? pit = null;
            if (_pointInTime)
            {
                body["sort"] = new object[] { new Dictionary<string, string> { ["_shard_doc"] = "asc" } };
                if (continuationToken == null)
                {
                    using var opened = await SendAsync(target, connection!, HttpMethod.Post,
                        Uri.EscapeDataString(sourceName) + "/_pit?keep_alive=" + KeepAlive, null, cancellationToken).ConfigureAwait(false);
                    pit = opened.RootElement.GetProperty("id").GetString();
                }
                else
                {
                    using var token = JsonDocument.Parse(continuationToken);
                    if (token.RootElement.GetProperty("index").GetString() != sourceName)
                        throw new ArgumentException("The continuation token does not belong to this index.");
                    pit = token.RootElement.GetProperty("pit").GetString();
                    body["search_after"] = new[] { token.RootElement.GetProperty("after").Clone() };
                }
                body["pit"] = new Dictionary<string, string> { ["id"] = pit!, ["keep_alive"] = KeepAlive };
                path = "_search";
            }
            else
            {
                body["sort"] = new object[] { new Dictionary<string, string> { ["_id"] = "asc" } };
                if (continuationToken != null) body["search_after"] = new[] { continuationToken };
                path = Uri.EscapeDataString(sourceName) + "/_search";
            }

            using var answer = await SendAsync(target, connection!, HttpMethod.Post, path, JsonSerializer.Serialize(body), cancellationToken)
                .ConfigureAwait(false);
            var root = answer.RootElement;
            if (root.GetProperty("_shards").GetProperty("failed").GetInt32() != 0 || root.GetProperty("timed_out").GetBoolean())
                throw new InvalidDataException($"{_product} answered with part of the data missing.");
            var hits = root.GetProperty("hits").GetProperty("hits").EnumerateArray().ToList();
            var records = new List<NativeRecord>();
            foreach (var hit in hits.Take(limit))
            {
                if (!hit.TryGetProperty("_source", out var source))
                    throw new InvalidDataException($"Index '{sourceName}' does not store _source, so its documents cannot be read.");
                records.Add(new NativeRecord(sourceName, hit.GetProperty("_id").GetString()!,
                    source.EnumerateObject().ToDictionary(field => field.Name, field => Value(field.Value), StringComparer.Ordinal)));
            }

            var more = hits.Count > limit;
            if (_pointInTime && root.TryGetProperty("pit_id", out var renewed)) pit = renewed.GetString();
            string? next = null;
            if (more)
                next = _pointInTime
                    ? JsonSerializer.Serialize(new Dictionary<string, object?>
                        { ["index"] = sourceName, ["pit"] = pit, ["after"] = hits[limit - 1].GetProperty("sort")[0].Clone() })
                    : records[^1].NativeKey;
            else if (_pointInTime)
            {
                using var closed = await SendAsync(target, connection!, HttpMethod.Delete, "_pit",
                    JsonSerializer.Serialize(new Dictionary<string, string?> { ["id"] = pit }), cancellationToken).ConfigureAwait(false);
            }
            result.Result = new NativeRecordPage(records, next!);
        }
        catch (Exception cause) when (IsFailure(cause, cancellationToken))
        {
            Fail(result, connection, cause, $"Reading {_product} index '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
        }
        return result;
    }

    private async Task<JsonDocument> SendAsync(Target target, NativeConnection connection, HttpMethod method, string path, string? body,
        CancellationToken cancellationToken)
    {
        await NativeConnectionGuard.EnsurePublicHostAsync(target.Server.DnsSafeHost, cancellationToken).ConfigureAwait(false);
        using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
        {
            Timeout = NativeImportOptions.ReadTimeout,
            MaxResponseContentBufferSize = MaximumResponseBytes
        };
        using var request = new HttpRequestMessage(method, new Uri(target.Server, path));
        var apiKey = connection.Optional("apiKey");
        var username = connection.Optional("username");
        if (apiKey != null) request.Headers.Authorization = new AuthenticationHeaderValue("ApiKey", apiKey);
        else if (username != null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes(username + ":" + connection.Require("password"))));
        if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new InvalidDataException($"{_product} answered {(int)response.StatusCode}.");
        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
    }

    private static object Value(JsonElement value) => (value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null => null,
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number when value.TryGetDecimal(out var exact) => exact,
        _ => (object)value.GetRawText()
    })!;

    private static bool IsFailure(Exception cause, CancellationToken cancellationToken) =>
        cause is InvalidOperationException or InvalidDataException or ArgumentException or HttpRequestException or JsonException
            or KeyNotFoundException || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

    private static void Fail<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
    {
        var message = NativeConnectionGuard.Explain(cause);
        message = connection?.Redact(message, "password", "apiKey") ?? message;
        var refused = cause is NativeConnectionRefusedException;
        OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
        result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
    }

    private Target Parse(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException($"{_product} native import has no configured store: send a connection.");
        connection.RequireOnly(Settings);
        if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server)
            || !(server.Scheme == Uri.UriSchemeHttps || server.Scheme == Uri.UriSchemeHttp && NativeConnectionGuard.AllowPrivate)
            || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
            throw new NativeConnectionRefusedException($"url must be the https origin of a {_product} server; send credentials as separate settings.");
        if (connection.Optional("password") != null && connection.Optional("username") == null)
            throw new NativeConnectionRefusedException("A password needs a username.");
        return new Target(server, (connection.Optional("indices") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private sealed record Target(Uri Server, string[] Indices)
    {
        /// <summary>System (".") and OASIS indices are never read.</summary>
        public bool Allows(string name) => IndexName.IsMatch(name)
            && !name.StartsWith("oasis-", StringComparison.Ordinal) && !name.StartsWith("oasis_", StringComparison.Ordinal)
            && (Indices.Length == 0 || Indices.Contains(name, StringComparer.Ordinal));
    }
}
