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
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.CloudflareOASIS;

/// <summary>Reads an application prefix in a caller-owned Cloudflare Workers KV namespace.</summary>
public sealed class CloudflareNativeDataReader : INativeDataQueryProvider
{
    private const int MaximumKeys = 1000;
    private const int MaximumListingPages = 64;
    private const int RemotePageSize = 64;
    private const int MaximumValueBytes = 128 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly string[] ReservedPrefixes = ["oasis/", "avatar:", "avatar_detail:", "holon:", "index:"];
    private readonly Func<HttpMessageHandler> _transport;

    public CloudflareNativeDataReader() : this(() => NativeConnectionGuard.CreateGuardedHttpHandler()) { }

    internal CloudflareNativeDataReader(Func<HttpMessageHandler> transport) => _transport = transport;

    public ProviderType NativeDataProviderType => ProviderType.CloudflareOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var settings = Settings.Capture(connection);
        return $"cloudflare-workers-kv:{settings.Account}/{settings.Namespace}";
    }

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, backend, token) =>
        {
            await backend.ReadKeyPageAsync(settings.Prefix, null, RemotePageSize, token, 1024 * 1024);
            return [new NativeDataSource(settings.Prefix, "Workers KV application prefix")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, backend, token) =>
        {
            if (sourceName != settings.Prefix || pageSize is < 1 or > 1000 ||
                (continuationToken != null && !IsApplicationKey(continuationToken, settings.Prefix)))
                throw new ArgumentException("Select the configured prefix, a valid continuation key, and a page size from 1 to 1000.");

            var keys = await ListApplicationKeysAsync(backend, settings.Prefix, token);
            var remaining = keys.Where(key => StringComparer.Ordinal.Compare(key, continuationToken) > 0).ToArray();
            var window = remaining.Take(Math.Min(pageSize, 32)).ToArray();
            var records = new List<NativeRecord>();
            foreach (var key in window)
            {
                var value = await backend.ReadApplicationValueAsync(key, MaximumValueBytes, token);
                if (value == null)
                    continue;

                var fields = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["key"] = key,
                    ["valueBase64"] = Convert.ToBase64String(value)
                };
                try { fields["text"] = StrictUtf8.GetString(value); }
                catch (DecoderFallbackException) { }
                records.Add(new NativeRecord(sourceName, key, fields));
            }

            return new NativeRecordPage(records, window.Length < remaining.Length ? window[^1] : null);
        }, cancellationToken);

    private static async Task<string[]> ListApplicationKeysAsync(CloudflareRestBackend backend, string prefix, CancellationToken token)
    {
        var seenCursors = new HashSet<string>(StringComparer.Ordinal);
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        string? cursor = null;
        for (var pageNumber = 0; pageNumber < MaximumListingPages; pageNumber++)
        {
            var page = await backend.ReadKeyPageAsync(prefix, cursor, RemotePageSize, token, 1024 * 1024);
            foreach (var key in page.Keys)
                if (IsApplicationKey(key, prefix))
                    keys.Add(key);
            if (keys.Count > MaximumKeys)
                throw new InvalidDataException("Use a narrower application prefix with at most 1,000 keys.");
            cursor = page.Cursor;
            if (cursor == null)
                return keys.ToArray();
            if (cursor.Length > 4096 || !seenCursors.Add(cursor))
                throw new InvalidDataException("Cloudflare returned an invalid or repeated listing cursor.");
        }
        throw new InvalidDataException("Use a narrower application prefix with at most 64 listing pages.");
    }

    private static bool IsApplicationKey(string key, string prefix) =>
        key is not ("." or "..") && key.StartsWith(prefix, StringComparison.Ordinal) &&
        StrictUtf8.GetByteCount(key) <= 512 && !key.Any(character => char.IsWhiteSpace(character) || char.IsControl(character)) &&
        !ReservedPrefixes.Any(reserved => key.StartsWith(reserved, StringComparison.Ordinal));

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

    private async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, CloudflareRestBackend, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Settings.Capture(connection);
            using var client = new HttpClient(_transport());
            var backend = new CloudflareRestBackend(settings.Account, settings.Namespace, settings.Token, client);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            return new OASISResult<T>(await read(settings, backend, deadline.Token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException cause)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Workers KV read timed out. Try a narrower application prefix.");
        }
        catch (Exception cause) when (cause is CloudflareCommandRejectedException or ArgumentException or InvalidOperationException
            or HttpRequestException or JsonException or InvalidDataException or IOException or FormatException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Workers KV application prefix could not be read.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(string Account, string Namespace, string Token, string Prefix)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            var account = connection.Require("accountId");
            var space = connection.Require("namespaceId");
            var token = connection.Require("apiToken");
            var prefix = connection.Require("prefix");
            CloudflareRestBackend.Validate(account, space, token);
            if (string.IsNullOrEmpty(prefix) || !IsApplicationKey(prefix, prefix))
                throw new ArgumentException("Provide a nonempty application key prefix outside reserved OASIS namespaces.");
            return new Settings(account, space, token, prefix);
        }
    }
}
