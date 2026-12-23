#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Google.Apis.Auth.OAuth2;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.GoogleCloudOASIS
{
    /// <summary>
    /// Native data import from Google Cloud Storage with credentials the caller supplies (never the server's own). Each
    /// bucket is a source and each object a record keyed by its name. There is no configured store.
    /// </summary>
    public partial class GoogleCloudOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 100;
        private const long MaximumNativeJsonBytes = 1024 * 1024;
        private const int MaximumNativeResponseBytes = 16 * 1024 * 1024;
        private const string NativeTokenUri = "https://oauth2.googleapis.com/token";
        private const string NativeReadScope = "https://www.googleapis.com/auth/devstorage.read_only";
        private static readonly string[] NativeConnectionSettings =
            { "serviceAccountJson", "accessToken", "projectId", "buckets", "prefix", "endpoint" };

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.GoogleCloudOASIS;

        public string DescribeNativeConnection(NativeConnection connection)
        {
            if (connection == null) return null!;
            if (UsesPublicObjects(connection))
                PublicObjectSelection.Parse(connection);
            else
                NativeTarget.Parse(connection);
            // Bucket names are global, so the service itself identifies the data.
            return "gcs://storage.googleapis.com";
        }

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            if (UsesPublicObjects(connection))
                return await ListPublicObjectsAsync(connection, cancellationToken).ConfigureAwait(false);

            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                var names = new List<string>(target.Buckets);
                if (names.Count == 0)
                {
                    using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                    string? page = null;
                    do
                    {
                        using var listed = await GetNativeJsonAsync(client,
                            "storage/v1/b?project=" + Uri.EscapeDataString(connection.Require("projectId")) +
                            (page == null ? "" : "&pageToken=" + Uri.EscapeDataString(page)), cancellationToken).ConfigureAwait(false);
                        if (listed.RootElement.TryGetProperty("items", out var items))
                            names.AddRange(items.EnumerateArray().Select(item => item.GetProperty("name").GetString()!));
                        page = listed.RootElement.TryGetProperty("nextPageToken", out var next) ? next.GetString() : null;
                    } while (page != null);
                }
                result.Result = names.Where(target.Allows).OrderBy(name => name, StringComparer.Ordinal)
                    .Select(name => new NativeDataSource(name, "bucket", null)).ToList();
                result.Message = $"{result.Result.Count} buckets.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, "Listing Cloud Storage buckets failed", "NATIVE_IMPORT_LIST_FAILED");
            }
            return result;
        }

        public async Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null!, CancellationToken cancellationToken = default)
        {
            if (UsesPublicObjects(connection))
                return await ReadPublicObjectsAsync(sourceName, continuationToken, pageSize, connection, cancellationToken).ConfigureAwait(false);

            var result = new OASISResult<NativeRecordPage>();
            try
            {
                if (pageSize < 1) throw new ArgumentException("Page size must be at least 1.");
                var target = NativeTarget.Require(connection);
                if (sourceName == null || !target.Allows(sourceName))
                    throw new ArgumentException($"'{sourceName}' is not an importable bucket of this connection.");
                using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                var bucket = "storage/v1/b/" + Uri.EscapeDataString(sourceName) + "/o";
                var records = new List<NativeRecord>();
                var next = continuationToken;
                // The service may answer a page with no objects and more to come; never hand back an empty page with a token.
                do
                {
                    using var listed = await GetNativeJsonAsync(client, bucket + "?maxResults=" + Math.Min(pageSize, MaximumNativePage) +
                        (target.Prefix == null ? "" : "&prefix=" + Uri.EscapeDataString(target.Prefix)) +
                        (next == null ? "" : "&pageToken=" + Uri.EscapeDataString(next)), cancellationToken).ConfigureAwait(false);
                    if (listed.RootElement.TryGetProperty("items", out var items))
                        foreach (var item in items.EnumerateArray())
                            records.Add(await NativeObjectAsync(client, bucket, sourceName, item, cancellationToken).ConfigureAwait(false));
                    next = listed.RootElement.TryGetProperty("nextPageToken", out var token) ? token.GetString() : null;
                } while (records.Count == 0 && next != null);
                result.Result = new NativeRecordPage(records, next!);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, $"Reading Cloud Storage bucket '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        private static async Task<NativeRecord> NativeObjectAsync(HttpClient client, string bucket, string source, JsonElement item,
            CancellationToken cancellationToken)
        {
            string? Text(string name) => item.TryGetProperty(name, out var value) ? value.GetString() : null;
            var key = Text("name")!;
            var size = long.TryParse(Text("size"), out var parsed) ? parsed : 0;
            var fields = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["name"] = key, ["size"] = size, ["contentType"] = Text("contentType")!, ["etag"] = Text("etag")!, ["updated"] = Text("updated")!
            };
            if (key.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && size <= MaximumNativeJsonBytes)
            {
                using var response = await client.GetAsync(bucket + "/" + Uri.EscapeDataString(key) + "?alt=media", cancellationToken)
                    .ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) throw new InvalidDataException($"Cloud Storage answered {(int)response.StatusCode}.");
                try
                {
                    using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
                    if (document.RootElement.ValueKind == JsonValueKind.Object)
                        foreach (var property in document.RootElement.EnumerateObject())
                            if (!fields.ContainsKey(property.Name)) fields[property.Name] = NativeValue(property.Value);
                }
                catch (JsonException) { }
            }
            return new NativeRecord(source, key, fields);
        }

        private static async Task<HttpClient> ConnectNativeAsync(NativeTarget target, NativeConnection connection,
            CancellationToken cancellationToken)
        {
            var token = connection.Optional("accessToken");
            if (token == null) token = await ServiceAccountTokenAsync(connection.Require("serviceAccountJson"), cancellationToken).ConfigureAwait(false);
            await NativeConnectionGuard.EnsurePublicHostAsync(target.Endpoint.DnsSafeHost, cancellationToken).ConfigureAwait(false);
            var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = target.Endpoint, Timeout = NativeImportOptions.ReadTimeout, MaxResponseContentBufferSize = MaximumNativeResponseBytes
            };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        private static async Task<string> ServiceAccountTokenAsync(string json, CancellationToken cancellationToken)
        {
            // The key file names where to sign in; only Google's own address is accepted, so it cannot point the server elsewhere.
            try
            {
                using var document = JsonDocument.Parse(json);
                var root = document.RootElement;
                if (root.GetProperty("type").GetString() != "service_account"
                    || (root.TryGetProperty("token_uri", out var uri) && uri.GetString() != NativeTokenUri))
                    throw new NativeConnectionRefusedException("'serviceAccountJson' must be a Google service account key using Google's token address.");
            }
            catch (Exception cause) when (cause is JsonException or KeyNotFoundException or InvalidOperationException && cause is not NativeConnectionRefusedException)
            {
                throw new NativeConnectionRefusedException("'serviceAccountJson' is not a service account key.");
            }
            var credential = GoogleCredential.FromJson(json).CreateScoped(NativeReadScope);
            return await credential.UnderlyingCredential.GetAccessTokenForRequestAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        private static async Task<JsonDocument> GetNativeJsonAsync(HttpClient client, string path, CancellationToken cancellationToken)
        {
            using var response = await client.GetAsync(path, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new InvalidDataException($"Cloud Storage answered {(int)response.StatusCode}.");
            return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
        }

        private static object NativeValue(JsonElement value) => (value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
            JsonValueKind.Number when value.TryGetDecimal(out var exact) => exact,
            _ => (object)value.GetRawText()
        })!;

        private static bool IsNativeFailure(Exception cause, CancellationToken cancellationToken) =>
            cause is InvalidOperationException or InvalidDataException or ArgumentException or HttpRequestException or JsonException
                or KeyNotFoundException || cause.GetType().Name == "TokenResponseException"
                || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

        private static void NativeFailure<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
        {
            var message = NativeConnectionGuard.Explain(cause);
            message = connection?.Redact(message, "accessToken", "serviceAccountJson") ?? message;
            var refused = cause is NativeConnectionRefusedException;
            OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
            result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
        }

        private sealed record NativeTarget(Uri Endpoint, string[] Buckets, string? Prefix)
        {
            /// <summary>Buckets whose names start with "oasis" are never read.</summary>
            public bool Allows(string name) => !string.IsNullOrEmpty(name) && name.IndexOf('/') < 0
                && !name.StartsWith("oasis", StringComparison.Ordinal) && (Buckets.Length == 0 || Buckets.Contains(name, StringComparer.Ordinal));

            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("Cloud Storage native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                var endpoint = new Uri("https://storage.googleapis.com/");
                var other = connection.Optional("endpoint");
                // Another endpoint is only for a local emulator on a development machine.
                if (other != null && (!NativeConnectionGuard.AllowPrivate || !Uri.TryCreate(other, UriKind.Absolute, out endpoint!)))
                    throw new NativeConnectionRefusedException("'endpoint' is not accepted.");
                return new NativeTarget(endpoint,
                    (connection.Optional("buckets") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                    connection.Optional("prefix"));
            }
        }
    }
}
