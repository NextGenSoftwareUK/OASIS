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
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.PineconeOASIS
{
    /// <summary>
    /// Native data import from a caller's serverless Pinecone index. Each namespace is a source and each vector a record
    /// keyed by its id whose fields are its metadata; the vector values are left out. Only stats, list and fetch requests
    /// are sent. The <c>oasis</c> namespace is never read. There is no configured store.
    /// </summary>
    public partial class PineconeOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 100;
        private const string DefaultNamespaceSource = "__default__";
        private static readonly string[] NativeConnectionSettings = { "indexHost", "apiKey", "namespaces" };

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.PineconeOASIS;

        public string DescribeNativeConnection(NativeConnection connection) => connection == null
            ? null! : "pinecone://" + NativeTarget.Parse(connection).Index.Authority.ToLowerInvariant();

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                using var content = new StringContent("{}", Encoding.UTF8, "application/json");
                using var answer = await SendNativeAsync(client, HttpMethod.Post, "describe_index_stats", content, cancellationToken)
                    .ConfigureAwait(false);
                var sources = new List<NativeDataSource>();
                if (answer.RootElement.TryGetProperty("namespaces", out var namespaces))
                    foreach (var entry in namespaces.EnumerateObject())
                    {
                        var name = entry.Name.Length == 0 ? DefaultNamespaceSource : entry.Name;
                        if (!target.Allows(name)) continue;
                        long? count = entry.Value.TryGetProperty("vectorCount", out var vectors) && vectors.TryGetInt64(out var total) ? total : null;
                        sources.Add(new NativeDataSource(name, "namespace", count));
                    }
                result.Result = sources.OrderBy(source => source.Name, StringComparer.Ordinal).ToList();
                result.Message = $"{result.Result.Count} namespaces.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, "Listing Pinecone namespaces failed", "NATIVE_IMPORT_LIST_FAILED");
            }
            return result;
        }

        public async Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null!, CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<NativeRecordPage>();
            try
            {
                if (pageSize < 1) throw new ArgumentException("Page size must be at least 1.");
                var target = NativeTarget.Require(connection);
                if (sourceName == null || !target.Allows(sourceName))
                    throw new ArgumentException($"'{sourceName}' is not an importable namespace of this connection.");
                var space = "namespace=" + Uri.EscapeDataString(sourceName == DefaultNamespaceSource ? "" : sourceName);
                var limit = Math.Min(pageSize, MaximumNativePage);
                using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                var next = continuationToken;
                var ids = new List<string>();
                // A page of the listing may be empty and still have more to come; never hand back an empty page with a token.
                do
                {
                    using var listed = await SendNativeAsync(client, HttpMethod.Get, $"vectors/list?{space}&limit={limit}" +
                        (next == null ? "" : "&paginationToken=" + Uri.EscapeDataString(next)), null, cancellationToken).ConfigureAwait(false);
                    if (listed.RootElement.TryGetProperty("vectors", out var found))
                        ids.AddRange(found.EnumerateArray().Select(item => item.GetProperty("id").GetString()!));
                    next = listed.RootElement.TryGetProperty("pagination", out var pagination)
                        && pagination.TryGetProperty("next", out var token) && !string.IsNullOrEmpty(token.GetString()) ? token.GetString() : null;
                } while (ids.Count == 0 && next != null);

                var records = new List<NativeRecord>();
                if (ids.Count > 0)
                {
                    using var fetched = await SendNativeAsync(client, HttpMethod.Get,
                        $"vectors/fetch?{space}&" + string.Join("&", ids.Select(id => "ids=" + Uri.EscapeDataString(id))), null,
                        cancellationToken).ConfigureAwait(false);
                    var vectors = fetched.RootElement.GetProperty("vectors");
                    foreach (var id in ids)
                    {
                        // A vector deleted since it was listed is simply not in the answer.
                        if (!vectors.TryGetProperty(id, out var vector)) continue;
                        var fields = new Dictionary<string, object>(StringComparer.Ordinal);
                        if (vector.TryGetProperty("metadata", out var metadata) && metadata.ValueKind == JsonValueKind.Object)
                            foreach (var property in metadata.EnumerateObject()) fields[property.Name] = NativeValue(property.Value);
                        records.Add(new NativeRecord(sourceName, id, fields));
                    }
                }
                if (records.Count == 0 && next != null)
                    throw new InvalidOperationException("The vectors on this page were removed while being read; run the import again.");
                result.Result = new NativeRecordPage(records, next!);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, $"Reading Pinecone namespace '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        private static async Task<HttpClient> ConnectNativeAsync(NativeTarget target, NativeConnection connection, CancellationToken cancellationToken)
        {
            var key = connection.Require("apiKey");
            await NativeConnectionGuard.EnsurePublicHostAsync(target.Index.DnsSafeHost, cancellationToken).ConfigureAwait(false);
            var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = target.Index, Timeout = NativeImportOptions.ReadTimeout, MaxResponseContentBufferSize = 16 * 1024 * 1024
            };
            client.DefaultRequestHeaders.Add("Api-Key", key);
            client.DefaultRequestHeaders.Add("X-Pinecone-API-Version", PineconeKeyValueBackend.ApiVersion);
            return client;
        }

        private static async Task<JsonDocument> SendNativeAsync(HttpClient client, HttpMethod method, string path, HttpContent? content,
            CancellationToken cancellationToken)
        {
            using var request = new HttpRequestMessage(method, path) { Content = content };
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new InvalidDataException($"Pinecone answered {(int)response.StatusCode}.");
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
                or KeyNotFoundException or FormatException || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

        private static void NativeFailure<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
        {
            var message = NativeConnectionGuard.Explain(cause);
            message = connection?.Redact(message, "apiKey") ?? message;
            var refused = cause is NativeConnectionRefusedException;
            OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
            result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
        }

        private sealed record NativeTarget(Uri Index, string[] Namespaces)
        {
            public bool Allows(string name) => !string.IsNullOrEmpty(name) && !name.Equals(PineconeKeyValueBackend.Namespace, StringComparison.Ordinal)
                && (Namespaces.Length == 0 || Namespaces.Contains(name, StringComparer.Ordinal));

            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("Pinecone native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                if (!Uri.TryCreate(connection.Require("indexHost"), UriKind.Absolute, out var index)
                    || !(index.Scheme == Uri.UriSchemeHttps || index.Scheme == Uri.UriSchemeHttp && NativeConnectionGuard.AllowPrivate)
                    || !string.IsNullOrEmpty(index.UserInfo) || index.AbsolutePath != "/" || index.Query.Length > 0)
                    throw new NativeConnectionRefusedException("indexHost must be the https host of a Pinecone index.");
                return new NativeTarget(index,
                    (connection.Optional("namespaces") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }
    }
}
