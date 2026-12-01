#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.QdrantOASIS.UnitTests")]
[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.QdrantOASIS.IntegrationTests")]

namespace NextGenSoftware.OASIS.API.Providers.QdrantOASIS
{
    /// <summary>
    /// Reads the points other applications keep in Qdrant so NativeDataImportManager can holonize them. A caller-supplied
    /// <see cref="NativeConnection"/> names the server (<c>url</c>, optional <c>apiKey</c>, optional <c>collections</c>);
    /// each collection is a source and each point a record keyed by its id, paged with Qdrant's scroll offset. Records hold
    /// the point's payload, not its vectors. The OASIS collections are never read. A connection is required.
    /// </summary>
    public partial class QdrantOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private const int MaximumNativeImportBytes = 16 * 1024 * 1024;
        private static readonly Regex NativeIndexPattern = new Regex("^[A-Za-z0-9_][A-Za-z0-9_.-]{0,254}$", RegexOptions.CultureInvariant);
        private static readonly string[] NativeConnectionSettings = { "url", "apiKey", "collections" };
        private static readonly string[] OasisIndexes = { "oasis_avatars", "oasis_avatar_details", "oasis_holons" };

        /// <summary>The handler used to reach a caller's server. Replaced in tests; by default it checks every address before connecting.</summary>
        internal Func<HttpMessageHandler> NativeConnectionHandler { get; set; } = NativeConnectionGuard.CreateGuardedHttpHandler;

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.QdrantOASIS;

        public string? DescribeNativeConnection(NativeConnection? connection) =>
            connection == null ? null : "qdrant://" + ParseNativeConnection(connection).Server.Authority.ToLowerInvariant();

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection? connection = null,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = ParseNativeConnection(connection);
                var names = target.Indexes;
                if (names.Count == 0)
                {
                    using var listed = await GetNativeAsync(connection!, target.Server, "collections", cancellationToken);
                    names = listed.RootElement.GetProperty("result").GetProperty("collections").EnumerateArray()
                        .Select(collection => collection.GetProperty("name").GetString()!).Where(IsImportableIndex)
                        .OrderBy(name => name, StringComparer.Ordinal).ToList();
                }
                result.Result = names.Select(name => new NativeDataSource(name, "collection", null)).ToList();
                result.Message = $"{result.Result.Count} Qdrant collections.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                OASISErrorHandling.HandleError(ref result, $"Listing Qdrant collections failed: {NativeConnectionGuard.Explain(cause)}", cause);
                result.ErrorCode = cause is NativeConnectionRefusedException ? "NATIVE_IMPORT_UNAVAILABLE" : "NATIVE_IMPORT_LIST_FAILED";
            }
            return result;
        }

        public async Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken, int pageSize,
            NativeConnection? connection = null, CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<NativeRecordPage>();
            try
            {
                if (pageSize < 1) throw new ArgumentException("Page size must be at least 1.");
                var target = ParseNativeConnection(connection);
                if (!IsImportableIndex(sourceName) || target.Indexes.Count > 0 && !target.Indexes.Contains(sourceName, StringComparer.Ordinal))
                    throw new ArgumentException($"'{sourceName}' is not an importable collection of this connection.");
                // The token is the JSON of the next point id Qdrant returned: an unsigned integer or a UUID string.
                object? offset = null;
                if (continuationToken != null)
                {
                    if (ulong.TryParse(continuationToken, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) offset = number;
                    else if (Guid.TryParse(continuationToken, out var uuid)) offset = uuid;
                    else throw new ArgumentException("The continuation token is not one this reader issued.");
                }
                var body = new Dictionary<string, object> { ["limit"] = Math.Min(pageSize, MaximumNativePage), ["with_payload"] = true, ["with_vector"] = false };
                if (offset != null) body["offset"] = offset;

                using var answer = await SendNativeAsync(connection!, HttpMethod.Post, new Uri(target.Server, $"collections/{sourceName}/points/scroll"),
                    new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json"), cancellationToken);
                var scrolled = answer.RootElement.GetProperty("result");
                var records = scrolled.GetProperty("points").EnumerateArray().Select(point =>
                {
                    var fields = point.TryGetProperty("payload", out var payload) && payload.ValueKind == JsonValueKind.Object
                        ? payload.EnumerateObject().ToDictionary(field => field.Name, field => NativeValue(field.Value), StringComparer.Ordinal)
                        : new Dictionary<string, object?>(StringComparer.Ordinal);
                    return new NativeRecord(sourceName, PointKey(point.GetProperty("id")), fields);
                }).ToList();
                var next = scrolled.TryGetProperty("next_page_offset", out var following) && following.ValueKind != JsonValueKind.Null
                    ? PointKey(following) : null;
                result.Result = new NativeRecordPage(records, next);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                OASISErrorHandling.HandleError(ref result, $"Reading Qdrant collection '{sourceName}' failed: {NativeConnectionGuard.Explain(cause)}", cause);
                result.ErrorCode = cause is NativeConnectionRefusedException ? "NATIVE_IMPORT_UNAVAILABLE" : "NATIVE_IMPORT_READ_FAILED";
            }
            return result;
        }

        private static bool IsNativeFailure(Exception cause, CancellationToken cancellationToken) =>
            cause is InvalidOperationException or InvalidDataException or ArgumentException or HttpRequestException or JsonException
                or KeyNotFoundException || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

        private static bool IsImportableIndex(string name) =>
            name != null && NativeIndexPattern.IsMatch(name) && !OasisIndexes.Contains(name, StringComparer.Ordinal);

        /// <summary>Numbers keep integer or decimal precision; nested objects and arrays stay as their JSON text.</summary>
        private static object? NativeValue(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
            JsonValueKind.Number when value.TryGetDecimal(out var exact) => exact,
            _ => value.GetRawText()
        };

        private static string PointKey(JsonElement id) => id.ValueKind == JsonValueKind.String ? id.GetString()! : id.GetRawText();

        private Task<JsonDocument> GetNativeAsync(NativeConnection connection, Uri server, string path, CancellationToken cancellationToken) =>
            SendNativeAsync(connection, HttpMethod.Get, new Uri(server, path), null, cancellationToken);

        private async Task<JsonDocument> SendNativeAsync(NativeConnection connection, HttpMethod method, Uri address, HttpContent? content,
            CancellationToken cancellationToken)
        {
            using var http = new HttpClient(NativeConnectionHandler(), disposeHandler: true)
            {
                Timeout = NativeImportOptions.ReadTimeout,
                MaxResponseContentBufferSize = MaximumNativeImportBytes
            };
            using var request = new HttpRequestMessage(method, address) { Content = content };
            var apiKey = connection.Optional("apiKey");
            if (apiKey != null) request.Headers.Add("api-key", apiKey);
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new InvalidDataException($"Qdrant answered {(int)response.StatusCode}.");
            return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken));
        }

        private static (Uri Server, List<string> Indexes) ParseNativeConnection(NativeConnection? connection)
        {
            if (connection == null)
                throw new NativeConnectionRefusedException("Qdrant import needs a connection: url and, usually, apiKey.");
            connection.RequireOnly(NativeConnectionSettings);
            if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server) || server.Scheme != Uri.UriSchemeHttps
                || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                throw new NativeConnectionRefusedException("url must be the https origin of a Qdrant server; send the key as apiKey.");
            var indexes = (connection.Optional("collections") ?? "").Split(',').Select(name => name.Trim()).Where(name => name.Length > 0)
                .Distinct(StringComparer.Ordinal).ToList();
            if (indexes.Any(name => !IsImportableIndex(name)))
                throw new NativeConnectionRefusedException("collections must name Qdrant collections, excluding the OASIS ones.");
            return (server, indexes);
        }
    }
}
