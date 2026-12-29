using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.EdgeStorage.ProtocolTests")]

namespace NextGenSoftware.OASIS.API.Providers.FastlyOASIS
{
    /// <summary>
    /// Stores OASIS avatars and holons in a Fastly KV Store through the Fastly API
    /// (https://api.fastly.com/resources/stores/kv/{store_id}/keys/{key}), so Compute@Edge services can read them at the edge.
    /// </summary>
    public partial class FastlyOASIS : KeyValueStorageProviderBase, IOASISDBStorageProvider
    {
        public FastlyOASIS(string apiToken, string storeId) : this(new FastlyKvBackend(apiToken, storeId, null))
        {
        }

        /// <summary>
        /// Stores OASIS data in the KV store of the OASIS KV Compute service (ComputeService/ in this package), which reads
        /// and writes Fastly KV from inside Compute. <paramref name="computeServiceUrl"/> is the service's https domain on
        /// Fastly, or a loopback http address of Fastly's local runtime (Viceroy).
        /// </summary>
        public FastlyOASIS(Uri computeServiceUrl, string serviceToken) : this(new FastlyComputeKvBackend(computeServiceUrl, serviceToken, null))
        {
        }

        internal FastlyOASIS(IKeyValueBackend backend) : base(backend)
        {
            ProviderName = "FastlyOASIS";
            ProviderDescription = "Fastly KV Store provider: OASIS avatars and holons served from Fastly's edge.";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.FastlyOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage);
            ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Network));
        }
    }

    /// <summary>
    /// KV operations through the OASIS KV Compute service (ComputeService/src/index.js), which uses the Fastly Compute KV Store
    /// API. Contract: bearer token on every request; GET health → {"kvStore":"oasis_kv"}; GET kv?key=K → 200 value / 404;
    /// PUT kv?key=K → 204; DELETE kv?key=K → 204, or 404 when the key is absent (success); GET keys?prefix=P[&amp;cursor=C] → {"keys":[...],"cursor":C|null}.
    /// </summary>
    internal sealed class FastlyComputeKvBackend : IKeyValueBackend, IDisposable
    {
        private const string KvStoreName = "oasis_kv";
        private readonly HttpClient _http;

        public FastlyComputeKvBackend(Uri computeServiceUrl, string serviceToken, HttpMessageHandler handler, int? maximumResponseBytes = null)
        {
            ArgumentNullException.ThrowIfNull(computeServiceUrl);
            if (!computeServiceUrl.IsAbsoluteUri || !(computeServiceUrl.Scheme == Uri.UriSchemeHttps || (computeServiceUrl.Scheme == Uri.UriSchemeHttp && computeServiceUrl.IsLoopback)))
                throw new ArgumentException("The Fastly Compute service URL must be https, or http on a loopback address (Fastly's local runtime).", nameof(computeServiceUrl));
            if (string.IsNullOrWhiteSpace(serviceToken) || serviceToken.Length < 32)
                throw new ArgumentException("The Fastly Compute service token (32+ characters) is required.", nameof(serviceToken));
            _http = handler == null ? new NextGenSoftware.OASIS.Providers.Shared.ProviderHttpClient() : new HttpClient(handler, disposeHandler: false);
            if (maximumResponseBytes.HasValue)
                _http.MaxResponseContentBufferSize = maximumResponseBytes.Value;
            _http.BaseAddress = new Uri(computeServiceUrl.AbsoluteUri.TrimEnd('/') + "/");
            _http.Timeout = TimeSpan.FromSeconds(60);
            _http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", serviceToken);
        }

        public void Dispose() => _http.Dispose();

        private static string KeyPath(string key) => "kv?key=" + Uri.EscapeDataString(key ?? throw new ArgumentNullException(nameof(key)));

        public async Task VerifyAsync(CancellationToken cancellationToken = default)
        {
            using var response = await _http.GetAsync("health", cancellationToken);
            await EnsureSuccessAsync(response, "report health", KvStoreName);
            using var health = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (!health.RootElement.TryGetProperty("kvStore", out var store) || store.ValueKind != JsonValueKind.String || store.GetString() != KvStoreName)
                throw new InvalidOperationException($"The Fastly Compute service did not report KV store '{KvStoreName}'.");
        }

        public async Task<string> GetAsync(string key, CancellationToken cancellationToken = default)
        {
            using var response = await _http.GetAsync(KeyPath(key), cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            await EnsureSuccessAsync(response, "get", key);
            return await response.Content.ReadAsStringAsync(cancellationToken);
        }

        public async Task PutAsync(string key, string value, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(value);
            using var content = new StringContent(value, Encoding.UTF8, "text/plain");
            using var response = await _http.PutAsync(KeyPath(key), content, cancellationToken);
            await EnsureSuccessAsync(response, "put", key);
        }

        public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            using var response = await _http.DeleteAsync(KeyPath(key), cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound) return;
            await EnsureSuccessAsync(response, "delete", key);
        }

        public async Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(prefix);
            var keys = new List<string>();
            string cursor = null;
            do
            {
                var url = "keys?prefix=" + Uri.EscapeDataString(prefix) + (cursor == null ? string.Empty : "&cursor=" + Uri.EscapeDataString(cursor));
                using var response = await _http.GetAsync(url, cancellationToken);
                await EnsureSuccessAsync(response, "list", prefix);
                using var page = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
                if (!page.RootElement.TryGetProperty("keys", out var data) || data.ValueKind != JsonValueKind.Array
                    || !page.RootElement.TryGetProperty("cursor", out var next) || next.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
                    throw new InvalidOperationException($"The Fastly Compute service returned a malformed key page for prefix '{prefix}'.");
                foreach (var k in data.EnumerateArray()) keys.Add(k.GetString());
                var nextCursor = next.ValueKind == JsonValueKind.String ? next.GetString() : null;
                if (nextCursor != null && nextCursor == cursor)
                    throw new InvalidOperationException($"The Fastly Compute service repeated list cursor for prefix '{prefix}'.");
                cursor = nextCursor;
            } while (!string.IsNullOrEmpty(cursor));
            return keys;
        }

        private static async Task EnsureSuccessAsync(HttpResponseMessage response, string operation, string key)
        {
            if (response.IsSuccessStatusCode) return;
            var body = await response.Content.ReadAsStringAsync();
            throw new HttpRequestException($"Fastly Compute KV {operation} '{key}' failed: {(int)response.StatusCode} {response.ReasonPhrase} {body[..Math.Min(body.Length, 300)]}");
        }
    }

    internal sealed class FastlyKvBackend : IKeyValueBackend
    {
        private readonly HttpClient _http;
        private readonly string _storeId;

        public FastlyKvBackend(string apiToken, string storeId, HttpMessageHandler handler)
        {
            if (string.IsNullOrWhiteSpace(apiToken)) throw new ArgumentException("A Fastly API token is required.", nameof(apiToken));
            if (string.IsNullOrWhiteSpace(storeId)) throw new ArgumentException("A Fastly KV store id is required.", nameof(storeId));
            _storeId = storeId;
            _http = handler == null ? new NextGenSoftware.OASIS.Providers.Shared.ProviderHttpClient() : new HttpClient(handler, disposeHandler: false);
            _http.BaseAddress = new Uri("https://api.fastly.com/");
            _http.DefaultRequestHeaders.Add("Fastly-Key", apiToken);
            _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        }

        private string ItemPath(string key) => $"resources/stores/kv/{Uri.EscapeDataString(_storeId)}/keys/{Uri.EscapeDataString(key)}";

        public async Task<string> GetAsync(string key, CancellationToken cancellationToken = default)
        {
            using var response = await _http.GetAsync(ItemPath(key), cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            await EnsureSuccessAsync(response, "get", key);
            return await response.Content.ReadAsStringAsync(cancellationToken);
        }

        public async Task PutAsync(string key, string value, CancellationToken cancellationToken = default)
        {
            using var content = new ByteArrayContent(Encoding.UTF8.GetBytes(value));
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
            using var response = await _http.PutAsync(ItemPath(key), content, cancellationToken);
            await EnsureSuccessAsync(response, "put", key);
        }

        public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            using var response = await _http.DeleteAsync(ItemPath(key), cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound) return;
            await EnsureSuccessAsync(response, "delete", key);
        }

        public async Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken = default)
        {
            var keys = new List<string>();
            string cursor = null;
            do
            {
                var url = $"resources/stores/kv/{Uri.EscapeDataString(_storeId)}/keys?limit=1000&prefix={Uri.EscapeDataString(prefix)}"
                          + (cursor == null ? string.Empty : $"&cursor={Uri.EscapeDataString(cursor)}");
                using var response = await _http.GetAsync(url, cancellationToken);
                await EnsureSuccessAsync(response, "list", prefix);
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
                if (doc.RootElement.TryGetProperty("data", out var data))
                    foreach (var k in data.EnumerateArray()) keys.Add(k.GetString());
                cursor = doc.RootElement.TryGetProperty("meta", out var meta) && meta.TryGetProperty("next_cursor", out var next) && next.ValueKind == JsonValueKind.String
                    ? next.GetString() : null;
            } while (!string.IsNullOrEmpty(cursor));
            return keys;
        }

        public async Task VerifyAsync(CancellationToken cancellationToken = default)
        {
            using var response = await _http.GetAsync($"resources/stores/kv/{Uri.EscapeDataString(_storeId)}", cancellationToken);
            await EnsureSuccessAsync(response, "open store", _storeId);
        }

        private static async Task EnsureSuccessAsync(HttpResponseMessage response, string operation, string key)
        {
            if (response.IsSuccessStatusCode) return;
            var body = await response.Content.ReadAsStringAsync();
            throw new HttpRequestException($"Fastly KV {operation} '{key}' failed: {(int)response.StatusCode} {response.ReasonPhrase} {body}");
        }
    }
}
