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

[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.ChromaOASIS.UnitTests")]
[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.ChromaOASIS.IntegrationTests")]

namespace NextGenSoftware.OASIS.API.Providers.ChromaOASIS
{
    /// <summary>
    /// Reads the items other applications keep in Chroma (v2 API) so NativeDataImportManager can holonize them. A
    /// caller-supplied <see cref="NativeConnection"/> names the server (<c>url</c>, optional <c>token</c>, <c>tenant</c>,
    /// <c>database</c> and <c>collections</c>); each collection is a source and each item a record keyed by its id, holding
    /// its metadata and document, not its embedding. The OASIS collections are never read. A connection is required.
    /// <para>
    /// Chroma pages by offset, so items added or removed while an import runs can shift later pages.
    /// </para>
    /// </summary>
    public partial class ChromaOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private const int MaximumNativeImportBytes = 16 * 1024 * 1024;
        private static readonly Regex NativeIndexPattern = new Regex("^[A-Za-z0-9][A-Za-z0-9._-]{1,510}$", RegexOptions.CultureInvariant);
        private static readonly string[] NativeConnectionSettings = { "url", "token", "tenant", "database", "collections" };
        private static readonly string[] OasisIndexes = { CollAvatars, CollAvatarDetails, CollHolons };

        /// <summary>The handler used to reach a caller's server. Replaced in tests; by default it checks every address before connecting.</summary>
        internal Func<HttpMessageHandler> NativeConnectionHandler { get; set; } = NativeConnectionGuard.CreateGuardedHttpHandler;

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.ChromaOASIS;

        public string? DescribeNativeConnection(NativeConnection? connection) =>
            connection == null ? null : "chroma://" + ParseNativeConnection(connection).Server.Authority.ToLowerInvariant() + "/" + Scope(connection);

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection? connection = null,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = ParseNativeConnection(connection);
                var names = target.Indexes;
                if (names.Count == 0)
                    names = (await CollectionsAsync(connection!, target.Server, cancellationToken)).Keys
                        .Where(IsImportableIndex).OrderBy(name => name, StringComparer.Ordinal).ToList();
                result.Result = names.Select(name => new NativeDataSource(name, "collection", null)).ToList();
                result.Message = $"{result.Result.Count} Chroma collections.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                OASISErrorHandling.HandleError(ref result, $"Listing Chroma collections failed: {NativeConnectionGuard.Explain(cause)}", cause);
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
                long offset = 0;
                if (continuationToken != null && !long.TryParse(continuationToken, NumberStyles.None, CultureInfo.InvariantCulture, out offset))
                    throw new ArgumentException("The continuation token is not one this reader issued.");
                var limit = Math.Min(pageSize, MaximumNativePage);
                if (!(await CollectionsAsync(connection!, target.Server, cancellationToken)).TryGetValue(sourceName, out var collectionId))
                    throw new ArgumentException($"The server has no collection named '{sourceName}'.");
                var body = JsonSerializer.Serialize(new Dictionary<string, object>
                { ["limit"] = limit, ["offset"] = offset, ["include"] = new[] { "metadatas", "documents" } });
                using var answer = await SendNativeAsync(connection!, HttpMethod.Post,
                    new Uri(target.Server, $"api/v2/{Scope(connection!)}/collections/{collectionId:D}/get"),
                    new StringContent(body, System.Text.Encoding.UTF8, "application/json"), cancellationToken);
                var ids = answer.RootElement.GetProperty("ids");
                var metadatas = answer.RootElement.GetProperty("metadatas");
                var documents = answer.RootElement.GetProperty("documents");
                var records = new List<NativeRecord>();
                for (var index = 0; index < ids.GetArrayLength(); index++)
                {
                    var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
                    if (metadatas[index].ValueKind == JsonValueKind.Object)
                        foreach (var field in metadatas[index].EnumerateObject()) fields[field.Name] = NativeValue(field.Value);
                    // A metadata key called "document" keeps its value; the item's text then goes under "chroma:document".
                    fields[fields.ContainsKey("document") ? "chroma:document" : "document"] = NativeValue(documents[index]);
                    records.Add(new NativeRecord(sourceName, ids[index].GetString()!, fields));
                }
                result.Result = new NativeRecordPage(records,
                    records.Count == limit ? (offset + limit).ToString(CultureInfo.InvariantCulture) : null);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                OASISErrorHandling.HandleError(ref result, $"Reading Chroma collection '{sourceName}' failed: {NativeConnectionGuard.Explain(cause)}", cause);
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

        private static string Scope(NativeConnection connection) =>
            $"tenants/{Uri.EscapeDataString(connection.Optional("tenant") ?? "default_tenant")}/databases/{Uri.EscapeDataString(connection.Optional("database") ?? "default_database")}";

        private async Task<Dictionary<string, Guid>> CollectionsAsync(NativeConnection connection, Uri server, CancellationToken cancellationToken)
        {
            var collections = new Dictionary<string, Guid>(StringComparer.Ordinal);
            const int batch = 500;
            for (var offset = 0; ; offset += batch)
            {
                if (offset >= 5000) throw new InvalidDataException("The server has too many collections; name the ones to import.");
                using var listed = await SendNativeAsync(connection, HttpMethod.Get,
                    new Uri(server, $"api/v2/{Scope(connection)}/collections?limit={batch}&offset={offset}"), null, cancellationToken);
                foreach (var collection in listed.RootElement.EnumerateArray())
                    collections[collection.GetProperty("name").GetString()!] = collection.GetProperty("id").GetGuid();
                if (listed.RootElement.GetArrayLength() < batch) return collections;
            }
        }

        private async Task<JsonDocument> SendNativeAsync(NativeConnection connection, HttpMethod method, Uri address, HttpContent? content,
            CancellationToken cancellationToken)
        {
            using var http = new HttpClient(NativeConnectionHandler(), disposeHandler: true)
            {
                Timeout = NativeImportOptions.ReadTimeout,
                MaxResponseContentBufferSize = MaximumNativeImportBytes
            };
            using var request = new HttpRequestMessage(method, address) { Content = content };
            var token = connection.Optional("token");
            if (token != null) request.Headers.Add("x-chroma-token", token);
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new InvalidDataException($"Chroma answered {(int)response.StatusCode}.");
            return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken));
        }

        private static (Uri Server, List<string> Indexes) ParseNativeConnection(NativeConnection? connection)
        {
            if (connection == null)
                throw new NativeConnectionRefusedException("Chroma import needs a connection: url and, usually, token.");
            connection.RequireOnly(NativeConnectionSettings);
            if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server) || server.Scheme != Uri.UriSchemeHttps
                || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                throw new NativeConnectionRefusedException("url must be the https origin of a Chroma server; send credentials as token.");
            var indexes = (connection.Optional("collections") ?? "").Split(',').Select(name => name.Trim()).Where(name => name.Length > 0)
                .Distinct(StringComparer.Ordinal).ToList();
            if (indexes.Any(name => !IsImportableIndex(name)))
                throw new NativeConnectionRefusedException("collections must name Chroma collections, excluding the OASIS ones.");
            return (server, indexes);
        }
    }
}
