#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.NetlifyBlobsOASIS;

/// <summary>Reads exact application blobs from a caller-owned Netlify site store.</summary>
public sealed class NetlifyBlobsNativeDataReader : INativeDataQueryProvider
{
    private const int MaximumKeys = 1000;
    private const int MaximumBytes = 128 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly Regex SitePattern = new(@"\A[A-Za-z0-9][A-Za-z0-9-]{0,63}\z", RegexOptions.CultureInvariant);

    public ProviderType NativeDataProviderType => ProviderType.NetlifyBlobsOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) =>
        "netlify-blobs:" + Settings.Capture(connection).Site;

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, backend, token) =>
        {
            await backend.VerifyAsync(token);
            return [new NativeDataSource(settings.Store, "Netlify Blobs site store")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync(connection, async (settings, backend, token) =>
        {
            if (sourceName != settings.Store || pageSize is < 1 or > 1000 ||
                (continuationToken != null && !IsBlobKey(continuationToken, settings.Prefix)))
                throw new ArgumentException("Select the configured store, a valid continuation key, and a page size from 1 to 1000.");

            var keys = await backend.ListKeysAsync(settings.Prefix, MaximumKeys, token);
            if (keys.Any(key => !IsBlobKey(key, settings.Prefix)))
                throw new InvalidDataException("Netlify returned a blob key outside the application prefix or with unsupported path segments.");
            var remaining = keys.Distinct(StringComparer.Ordinal).OrderBy(key => key, StringComparer.Ordinal)
                .Where(key => StringComparer.Ordinal.Compare(key, continuationToken) > 0).ToArray();
            var window = remaining.Take(Math.Min(pageSize, 32)).ToArray();
            var records = new List<NativeRecord>();
            foreach (var key in window)
            {
                var bytes = await backend.GetApplicationBytesAsync(key, MaximumBytes, token);
                if (bytes == null)
                    continue;
                var fields = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["key"] = key,
                    ["valueBase64"] = Convert.ToBase64String(bytes)
                };
                try { fields["text"] = StrictUtf8.GetString(bytes); }
                catch (DecoderFallbackException) { }
                records.Add(new NativeRecord(sourceName, key, fields));
            }

            return new NativeRecordPage(records, window.Length < remaining.Length ? window[^1] : null);
        }, cancellationToken);

    private static bool IsBlobKey(string? key, string prefix) =>
        !string.IsNullOrEmpty(key) && key.StartsWith(prefix, StringComparison.Ordinal) &&
        StrictUtf8.GetByteCount(key) <= 1024 && !key.Any(char.IsControl) &&
        !key.Split('/').Any(segment => segment is "." or "..");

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

    private static async Task<OASISResult<T>> ReadAsync<T>(NativeConnection? connection,
        Func<Settings, NetlifyBlobsBackend, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Settings.Capture(connection);
            using var handler = NativeConnectionGuard.CreateGuardedHttpHandler();
            using var backend = new NetlifyBlobsBackend(settings.Site, settings.AccessToken, settings.Store,
                settings.RuntimeEndpoint?.AbsoluteUri ?? "https://api.netlify.com", handler,
                runtimeAccess: settings.RuntimeEndpoint != null, maximumResponseBytes: 1024 * 1024);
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Netlify application blob read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or HttpRequestException
            or JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Netlify application blob store could not be read.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(string Site, string Store, string AccessToken, string Prefix, Uri? RuntimeEndpoint)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            var site = connection.Require("siteId");
            var store = connection.Require("storeName");
            var prefix = connection.Optional("prefix") ?? "";
            if (!SitePattern.IsMatch(site) || StrictUtf8.GetByteCount(store) > 64 ||
                store.Any(character => char.IsControl(character) || character is '/' or '\\') ||
                (prefix.Length > 0 && !IsBlobKey(prefix, prefix)))
                throw new ArgumentException("Provide a site ID, a site store name and a valid optional blob prefix.");

            Uri? runtime = null;
            var endpoint = connection.Optional("runtimeEndpoint");
            if (endpoint != null &&
                (!Uri.TryCreate(endpoint, UriKind.Absolute, out runtime) ||
                string.IsNullOrEmpty(runtime.Host) || !string.IsNullOrEmpty(runtime.UserInfo) ||
                runtime.AbsolutePath != "/" || runtime.Query.Length != 0 || runtime.Fragment.Length != 0 ||
                !(runtime.Scheme == "https" || (runtime.Scheme == "http" && runtime.IsLoopback && NativeConnectionGuard.AllowPrivate))))
                throw new NativeConnectionRefusedException("Provide an HTTPS uncached Netlify runtime origin.");
            return new Settings(site, store, connection.Require("accessToken"), prefix, runtime);
        }
    }
}
