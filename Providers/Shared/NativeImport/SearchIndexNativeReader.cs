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
using NextGenSoftware.OASIS.API.Core.Queries;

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

    /// <summary>
    /// Virtual mapping query: the mapping decides what can be compared exactly, the filter runs in the search engine before
    /// the ordered limit, and nothing is imported. Elasticsearch orders a point in time by _shard_doc, OpenSearch by _id.
    /// </summary>
    public async Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryAsync(string sourceName, IReadOnlyList<NativeRecordFilter> filters,
        IReadOnlyList<string> fields, int limit, NativeConnection? connection, CancellationToken cancellationToken)
    {
        string[] requested;
        try
        {
            filters = NativeRecordFilter.Capture(filters);
            if (limit < 1 || limit > 100 || fields == null || fields.Count < 1 || fields.Count > 32) throw new ArgumentException();
            requested = fields.ToArray();
            if (requested.Any(field => string.IsNullOrWhiteSpace(field) || field.Length > 256) ||
                requested.Distinct(StringComparer.Ordinal).Count() != requested.Length)
                throw new ArgumentException();
        }
        catch (ArgumentException)
        {
            return QueryError("NATIVE_QUERY_INVALID", "Use one to eight typed predicates, one to 32 fields and a limit up to 100.");
        }

        try
        {
            var target = Parse(connection);
            if (sourceName == null || !target.Allows(sourceName))
                return QueryError("NATIVE_QUERY_INVALID", "The connection does not admit an index with that name.");
            using var mapped = await SendAsync(target, connection!, HttpMethod.Get, Uri.EscapeDataString(sourceName) + "/_mapping", null,
                cancellationToken).ConfigureAwait(false);
            // An alias or data stream answers with other index names; only one concrete index is queried.
            if (!mapped.RootElement.TryGetProperty(sourceName, out var index)
                || !index.GetProperty("mappings").TryGetProperty("properties", out var properties))
                return QueryError("NATIVE_QUERY_INVALID", "The source must be one index with a field mapping.");

            var clauses = new List<object>(filters.Count);
            foreach (var filter in filters)
            {
                var clause = Clause(filter, properties);
                if (clause == null)
                    return QueryError("NATIVE_QUERY_INVALID", "Search indices compare keyword text and booleans by equality and " +
                        "numbers by order; analysed text without a keyword sub-field, string functions and other types are refused.");
                clauses.Add(clause);
            }

            var body = new Dictionary<string, object>
            {
                ["size"] = limit, ["track_total_hits"] = false,
                ["query"] = new { @bool = new { filter = clauses } }
            };
            string path;
            string? pit = null;
            if (_pointInTime)
            {
                using var opened = await SendAsync(target, connection!, HttpMethod.Post,
                    Uri.EscapeDataString(sourceName) + "/_pit?keep_alive=1m", null, cancellationToken).ConfigureAwait(false);
                pit = opened.RootElement.GetProperty("id").GetString();
                body["pit"] = new Dictionary<string, string> { ["id"] = pit!, ["keep_alive"] = "1m" };
                body["sort"] = new object[] { new Dictionary<string, string> { ["_shard_doc"] = "asc" } };
                path = "_search";
            }
            else
            {
                body["sort"] = new object[] { new Dictionary<string, string> { ["_id"] = "asc" } };
                path = Uri.EscapeDataString(sourceName) + "/_search";
            }

            try
            {
                using var answer = await SendAsync(target, connection!, HttpMethod.Post, path, JsonSerializer.Serialize(body),
                    cancellationToken).ConfigureAwait(false);
                var root = answer.RootElement;
                if (root.GetProperty("_shards").GetProperty("failed").GetInt32() != 0 || root.GetProperty("timed_out").GetBoolean())
                    throw new InvalidDataException($"{_product} answered with part of the data missing.");
                var records = new List<NativeRecord>(limit);
                foreach (var hit in root.GetProperty("hits").GetProperty("hits").EnumerateArray())
                {
                    if (!hit.TryGetProperty("_source", out var source))
                        throw new InvalidDataException($"Index '{sourceName}' does not store _source.");
                    // The mapping cannot say whether a field holds arrays, so a matched array makes the comparison ambiguous.
                    if (filters.Any(filter => source.TryGetProperty(filter.Field, out var held) && held.ValueKind == JsonValueKind.Array))
                        return QueryError("NATIVE_QUERY_INVALID", "A filtered field holds arrays in this index.");
                    records.Add(new NativeRecord(sourceName, hit.GetProperty("_id").GetString()!, requested.ToDictionary(name => name,
                        name => source.TryGetProperty(name, out var value) ? Value(value) : null!, StringComparer.Ordinal)));
                }
                return new OASISResult<IReadOnlyList<NativeRecord>>(records.AsReadOnly()) { IsLoaded = true };
            }
            finally
            {
                if (pit != null)
                    using (await SendAsync(target, connection!, HttpMethod.Delete, "_pit",
                        JsonSerializer.Serialize(new Dictionary<string, string> { ["id"] = pit }), cancellationToken).ConfigureAwait(false))
                    { }
            }
        }
        catch (NativeConnectionRefusedException)
        {
            return QueryError("NATIVE_IMPORT_CONNECTION_REFUSED", $"The named {_product} connection cannot be used.");
        }
        catch (Exception cause) when (IsFailure(cause, cancellationToken))
        {
            return QueryError("NATIVE_QUERY_FAILED", $"The native {_product} query failed.");
        }
    }

    /// <summary>One filter clause, or null when the mapped type cannot carry the comparison exactly. A document whose field
    /// is missing or holds several values does not match, so its negation is true.</summary>
    private static object? Clause(NativeRecordFilter filter, JsonElement properties)
    {
        if (filter.Function != NativeRecordFunction.None || !properties.TryGetProperty(filter.Field, out var mapping)
            || !mapping.TryGetProperty("type", out var declared))
            return null;
        var name = filter.Field;
        var type = declared.GetString();
        var ignoreAbove = int.MaxValue;
        if (type == "text" && filter.Value is string && mapping.TryGetProperty("fields", out var subFields)
            && subFields.TryGetProperty("keyword", out var keyword) && keyword.GetProperty("type").GetString() == "keyword")
        {
            (mapping, name, type) = (keyword, name + ".keyword", "keyword");
        }
        bool Off(string setting) => mapping.TryGetProperty(setting, out var value) && value.ValueKind == JsonValueKind.False;
        if (Off("index") || Off("doc_values") || mapping.TryGetProperty("normalizer", out _)) return null;
        if (mapping.TryGetProperty("ignore_above", out var above)) ignoreAbove = above.GetInt32();

        var equality = filter.Operator is CosmicQueryComparisonOperator.Equal or CosmicQueryComparisonOperator.NotEqual;
        var numeric = type is "long" or "integer" or "short" or "byte" or "double";
        var admitted = filter.Value switch
        {
            string text => equality && type == "keyword" && text.Length <= Math.Min(ignoreAbove, 4096),
            bool => equality && type == "boolean",
            int or long => numeric,
            double real => type == "double" && double.IsFinite(real),
            _ => false
        };
        if (!admitted) return null;

        object comparison = filter.Operator switch
        {
            CosmicQueryComparisonOperator.Equal or CosmicQueryComparisonOperator.NotEqual =>
                new { term = new Dictionary<string, object> { [name] = filter.Value } },
            CosmicQueryComparisonOperator.GreaterThan => Range("gt"),
            CosmicQueryComparisonOperator.GreaterThanOrEqual => Range("gte"),
            CosmicQueryComparisonOperator.LessThan => Range("lt"),
            CosmicQueryComparisonOperator.LessThanOrEqual => Range("lte"),
            _ => throw new ArgumentException("Unknown native comparison.")
        };
        object Range(string bound) => new
        {
            range = new Dictionary<string, object> { [name] = new Dictionary<string, object> { [bound] = filter.Value } }
        };
        var single = new
        {
            script = new { script = new { source = "doc[params.f].size() == 1", @params = new Dictionary<string, string> { ["f"] = name } } }
        };
        var match = new { @bool = new { filter = new object[] { comparison, single } } };
        return filter.Operator == CosmicQueryComparisonOperator.NotEqual ? new { @bool = new { must_not = new object[] { match } } } : match;
    }

    private static OASISResult<IReadOnlyList<NativeRecord>> QueryError(string code, string message) =>
        new OASISResult<IReadOnlyList<NativeRecord>> { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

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
