using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.EdgeStorage.ProtocolTests")]

namespace NextGenSoftware.OASIS.API.Providers.NetlifyBlobsOASIS
{
    /// <summary>
    /// Stores OASIS avatars and holons in a Netlify Blobs site store via the Netlify API, using the same protocol as
    /// the official @netlify/blobs client: reads and writes obtain a signed URL first, deletes and listings are direct.
    /// </summary>
    public partial class NetlifyBlobsOASIS : KeyValueStorageProviderBase, IOASISDBStorageProvider, IDisposable
    {
        public NetlifyBlobsOASIS(string siteId, string accessToken, string storeName = "oasis", string apiUrl = "https://api.netlify.com")
            : this(new NetlifyBlobsBackend(siteId, accessToken, storeName, apiUrl, null))
        {
        }

        /// <summary>
        /// Uses Netlify's explicitly supplied runtime credentials and uncached edge endpoint.
        /// The endpoint must be the platform's strong-consistency URL, not a cached edge URL or API URL.
        /// This is an explicit transport selection; API failures never switch transports.
        /// </summary>
        public static NetlifyBlobsOASIS FromRuntime(string siteId, string runtimeToken, Uri uncachedEdgeUrl, string storeName = "oasis")
        {
            if (uncachedEdgeUrl == null || !uncachedEdgeUrl.IsAbsoluteUri ||
                (uncachedEdgeUrl.Scheme != Uri.UriSchemeHttps && !(uncachedEdgeUrl.IsLoopback && uncachedEdgeUrl.Scheme == Uri.UriSchemeHttp)) ||
                uncachedEdgeUrl.AbsolutePath != "/" || !string.IsNullOrEmpty(uncachedEdgeUrl.Query) ||
                !string.IsNullOrEmpty(uncachedEdgeUrl.Fragment) || !string.IsNullOrEmpty(uncachedEdgeUrl.UserInfo))
                throw new ArgumentException("A platform-provided absolute uncached HTTPS edge origin is required (HTTP loopback is permitted for an isolated native server).", nameof(uncachedEdgeUrl));
            return new NetlifyBlobsOASIS(new NetlifyBlobsBackend(siteId, runtimeToken, storeName, uncachedEdgeUrl.AbsoluteUri, null, runtimeAccess: true));
        }

        public void Dispose()
        {
            IsProviderActivated = false;
            ((NetlifyBlobsBackend)Backend).Dispose();
            GC.SuppressFinalize(this);
        }

        internal NetlifyBlobsOASIS(NetlifyBlobsBackend backend) : base(backend, keyPrefix: string.Empty)
        {
            ProviderName = "NetlifyBlobsOASIS";
            ProviderDescription = "Netlify Blobs provider: OASIS avatars and holons in a Netlify site blob store.";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.NetlifyBlobsOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage);
            ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Network));
        }
    }

    internal sealed class NetlifyBlobsBackend : IKeyValueBackend, IDisposable
    {
        private const string SignedUrlAccept = "application/json;type=signed-url";
        private readonly HttpClient _api;
        private readonly HttpClient _signed;
        private readonly string _storePath;
        private readonly bool _runtimeAccess;

        public NetlifyBlobsBackend(string siteId, string accessToken, string storeName, string apiUrl, HttpMessageHandler handler, bool runtimeAccess = false, int? maximumResponseBytes = null)
        {
            if (string.IsNullOrWhiteSpace(siteId)) throw new ArgumentException("A Netlify site id is required.", nameof(siteId));
            if (string.IsNullOrWhiteSpace(accessToken)) throw new ArgumentException("A Netlify access token is required.", nameof(accessToken));
            if (string.IsNullOrWhiteSpace(storeName)) throw new ArgumentException("A blob store name is required.", nameof(storeName));

            _runtimeAccess = runtimeAccess;
            var siteStore = $"{Uri.EscapeDataString(siteId)}/{Uri.EscapeDataString("site:" + storeName)}";
            _storePath = runtimeAccess ? siteStore : "api/v1/blobs/" + siteStore;
            _api = handler == null ? new NextGenSoftware.OASIS.Providers.Shared.ProviderHttpClient() : new HttpClient(handler, disposeHandler: false);
            _api.BaseAddress = new Uri(apiUrl.TrimEnd('/') + "/");
            _api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            // Runtime requests use their runtime token directly. API-signed URLs must never receive the API token.
            _signed = runtimeAccess ? _api : (handler == null ? new NextGenSoftware.OASIS.Providers.Shared.ProviderHttpClient() : new HttpClient(handler, disposeHandler: false));
            if (maximumResponseBytes.HasValue)
            {
                _api.MaxResponseContentBufferSize = maximumResponseBytes.Value;
                _signed.MaxResponseContentBufferSize = maximumResponseBytes.Value;
            }
        }

        private string BlobPath(string key) => $"{_storePath}/{string.Join("/", key.Split('/').Select(Uri.EscapeDataString))}";

        private async Task<string> GetReadWriteUrlAsync(HttpMethod method, string key, CancellationToken ct)
        {
            if (_runtimeAccess) return new Uri(_api.BaseAddress, BlobPath(key)).AbsoluteUri;
            using var request = new HttpRequestMessage(method, BlobPath(key));
            // Netlify selects signed URL responses by the exact official client header value.
            request.Headers.TryAddWithoutValidation("Accept", SignedUrlAccept);
            using var response = await _api.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            await EnsureSuccessAsync(response, $"sign {method}", key);
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return doc.RootElement.GetProperty("url").GetString();
        }

        public async Task<string> GetAsync(string key, CancellationToken cancellationToken = default)
        {
            var url = await GetReadWriteUrlAsync(HttpMethod.Get, key, cancellationToken);
            if (url == null) return null;
            using var response = await _signed.GetAsync(url, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            await EnsureSuccessAsync(response, "get", key);
            return await response.Content.ReadAsStringAsync(cancellationToken);
        }

        public async Task PutAsync(string key, string value, CancellationToken cancellationToken = default)
        {
            var url = await GetReadWriteUrlAsync(HttpMethod.Put, key, cancellationToken)
                      ?? throw new HttpRequestException($"Netlify Blobs did not return an upload URL for '{key}'.");
            using var content = new ByteArrayContent(Encoding.UTF8.GetBytes(value));
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var response = await _signed.PutAsync(url, content, cancellationToken);
            await EnsureSuccessAsync(response, "put", key);
        }

        public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            using var response = await _api.DeleteAsync(BlobPath(key), cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound) return;
            await EnsureSuccessAsync(response, "delete", key);
        }

        public Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken = default) =>
            ListKeysAsync(prefix, null, cancellationToken);

        internal async Task<IReadOnlyList<string>> ListKeysAsync(string prefix, int? maximumKeys, CancellationToken cancellationToken)
        {
            var keys = new List<string>();
            var cursors = maximumKeys.HasValue ? new HashSet<string>(StringComparer.Ordinal) : null;
            string cursor = null;
            do
            {
                var url = $"{_storePath}?prefix={Uri.EscapeDataString(prefix)}" + (cursor == null ? string.Empty : $"&cursor={Uri.EscapeDataString(cursor)}");
                using var response = await _api.GetAsync(url, cancellationToken);
                await EnsureSuccessAsync(response, "list", prefix);
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
                if (doc.RootElement.TryGetProperty("blobs", out var blobs))
                    foreach (var blob in blobs.EnumerateArray()) keys.Add(blob.GetProperty("key").GetString());
                else if (maximumKeys.HasValue)
                    throw new InvalidDataException("Netlify did not return a blob listing.");

                if (keys.Count > maximumKeys)
                    throw new InvalidDataException("Use a narrower application blob prefix.");
                cursor = doc.RootElement.TryGetProperty("next_cursor", out var next) && next.ValueKind == JsonValueKind.String ? next.GetString() : null;
                if (!string.IsNullOrEmpty(cursor) && cursors != null &&
                    (cursor.Length > 4096 || cursors.Count >= 32 || !cursors.Add(cursor)))
                    throw new InvalidDataException("Netlify returned too many or invalid listing cursors.");
            } while (!string.IsNullOrEmpty(cursor));
            return keys;
        }

        internal async Task<byte[]> GetApplicationBytesAsync(string key, int maximumBytes, CancellationToken cancellationToken)
        {
            var url = await GetReadWriteUrlAsync(HttpMethod.Get, key, cancellationToken);
            if (url == null) return null;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var blobUri) ||
                !string.IsNullOrEmpty(blobUri.UserInfo) || !string.IsNullOrEmpty(blobUri.Fragment) ||
                !(blobUri.Scheme == "https" || (_runtimeAccess && blobUri.IsLoopback && blobUri.Scheme == "http")))
                throw new InvalidDataException("Netlify returned an invalid signed blob URL.");
            using var response = await _signed.GetAsync(blobUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > maximumBytes)
                throw new InvalidDataException("The Netlify application blob is oversized.");
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var bytes = new MemoryStream();
            var buffer = new byte[8192];
            int read;
            while ((read = await stream.ReadAsync(buffer, cancellationToken)) != 0)
            {
                if (bytes.Length + read > maximumBytes)
                    throw new InvalidDataException("The Netlify application blob is oversized.");
                bytes.Write(buffer, 0, read);
            }
            return bytes.ToArray();
        }

        public async Task VerifyAsync(CancellationToken cancellationToken = default)
        {
            using var response = await _api.GetAsync($"{_storePath}?prefix={Uri.EscapeDataString("__oasis_verify__")}", cancellationToken);
            await EnsureSuccessAsync(response, "open store", _storePath);
        }

        public void Dispose()
        {
            if (!ReferenceEquals(_signed, _api)) _signed.Dispose();
            _api.Dispose();
        }

        private static async Task EnsureSuccessAsync(HttpResponseMessage response, string operation, string key)
        {
            if (response.IsSuccessStatusCode) return;
            var body = await response.Content.ReadAsStringAsync();
            throw new HttpRequestException($"Netlify Blobs {operation} '{key}' failed: {(int)response.StatusCode} {response.ReasonPhrase} {body}");
        }
    }
}
