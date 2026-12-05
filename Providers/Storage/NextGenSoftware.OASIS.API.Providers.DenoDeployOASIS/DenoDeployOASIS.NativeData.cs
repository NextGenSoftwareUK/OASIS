#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.DenoDeployOASIS;

public partial class DenoDeployOASIS : INativeDataQueryProvider
{
    private static readonly string[] ReservedPrefixes = { "oasis/", "avatar:", "avatar_detail:", "holon:", "index:", "__oasis_" };
    private const int NativeKvPageSize = 500;

    public ProviderType NativeDataProviderType => Core.Enums.ProviderType.DenoDeployOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => NativeKvConnection(connection).Endpoint.AbsoluteUri;

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadKvAsync<IReadOnlyList<NativeDataSource>>(connection, async (backend, prefixes, token) =>
        {
            var sources = new List<NativeDataSource>();
            foreach (var prefix in prefixes)
            {
                await backend.ReadApplicationRangeAsync(prefix, null!, 1, token);
                sources.Add(new NativeDataSource(prefix, "key prefix"));
            }
            return sources;
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadKvAsync(connection, async (backend, prefixes, token) =>
        {
            if (pageSize < 1 || !prefixes.Contains(sourceName, StringComparer.Ordinal) || continuationToken is { Length: > 4096 })
                throw new ArgumentException("Select a listed Deno KV prefix and a valid page size and continuation token.");
            var size = Math.Min(pageSize, NativeKvPageSize);
            var after = continuationToken == null ? null : Convert.FromBase64String(continuationToken);
            var entries = await backend.ReadApplicationRangeAsync(sourceName, after!, size + 1, token);
            var records = entries.Take(size).Select(entry =>
            {
                var rawKey = Convert.ToBase64String(entry.Key.Span);
                var fields = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["keyBase64"] = rawKey,
                    ["valueBase64"] = Convert.ToBase64String(entry.Value.Span),
                    ["encoding"] = entry.Encoding.ToString(),
                    ["versionstamp"] = Convert.ToHexString(entry.Versionstamp.Span).ToLowerInvariant()
                };
                var singleString = SingleStringKey(entry.Key);
                if (singleString != null)
                    fields["key"] = singleString;
                return new NativeRecord(sourceName, rawKey, fields);
            }).ToArray();
            return new NativeRecordPage(records, entries.Count > size ? records[^1].NativeKey : null);
        }, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, new[] { new KeyValuePair<string, object>(matchField, matchValue) },
            fields, limit, connection, cancellationToken);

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
            return Task.FromResult(Error<IReadOnlyList<NativeRecord>>("NATIVE_QUERY_INVALID", "Select one to eight typed source predicates."));
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        NativeScanQuery.RunAsync(this, sourceName, filters, fields, limit, connection, cancellationToken);

    private static string? SingleStringKey(ByteString key)
    {
        var bytes = key.Span;
        for (var index = 1; index < bytes.Length; index++)
        {
            if (bytes[index] != 0)
                continue;
            if (index + 1 == bytes.Length)
                return DenoKvConnectBackend.DecodeKey(key);
            if (bytes[index + 1] != 255)
                return null;
            index++;
        }
        return null;
    }

    private static async Task<OASISResult<T>> ReadKvAsync<T>(NativeConnection? connection,
        Func<DenoKvConnectBackend, string[], CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var (endpoint, accessToken, prefixes) = NativeKvConnection(connection);
            using var handler = NativeConnectionGuard.CreateGuardedHttpHandler();
            using var backend = new DenoKvConnectBackend(endpoint.AbsoluteUri, accessToken, handler);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            return new OASISResult<T>(await read(backend, prefixes, deadline.Token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException cause)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Deno KV source read timed out.");
        }
        catch (Exception cause) when (cause is IOException or HttpRequestException or JsonException or
            InvalidOperationException or FormatException or ArgumentException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Deno KV source could not be read.");
        }
    }

    private static (Uri Endpoint, string Token, string[] Prefixes) NativeKvConnection(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Send a KV Connect URL, a read credential and application prefixes.");
        connection.RequireOnly("connectUrl", "accessToken", "prefixes");
        if (!Uri.TryCreate(connection.Require("connectUrl"), UriKind.Absolute, out var endpoint) ||
            (endpoint.Scheme != Uri.UriSchemeHttps &&
             !(endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)) ||
            endpoint.UserInfo.Length > 0 || endpoint.Query.Length > 0 || endpoint.Fragment.Length > 0)
            throw new NativeConnectionRefusedException("Supply a Deno KV Connect HTTPS URL without embedded credentials.");

        var prefixes = connection.Require("prefixes").Split(',', StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal).ToArray();
        if (prefixes.Length is < 1 or > 32 || prefixes.Any(prefix => string.IsNullOrWhiteSpace(prefix) ||
            Encoding.UTF8.GetByteCount(prefix) > 256 || prefix.Any(char.IsControl) || ReservedPrefixes.Any(reserved =>
                prefix.StartsWith(reserved, StringComparison.Ordinal) || reserved.StartsWith(prefix, StringComparison.Ordinal))))
            throw new NativeConnectionRefusedException("Supply up to 32 nonempty application prefixes outside the reserved OASIS ranges.");
        var accessToken = connection.Require("accessToken");
        if (accessToken.Length > 4096 || accessToken.Any(character => char.IsWhiteSpace(character) || char.IsControl(character)))
            throw new NativeConnectionRefusedException("The Deno KV access token is invalid.");
        return (endpoint, accessToken, prefixes);
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
}
