#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.MeilisearchOASIS.UnitTests")]
[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.MeilisearchOASIS.IntegrationTests")]

namespace NextGenSoftware.OASIS.API.Providers.MeilisearchOASIS
{
    /// <summary>
    /// Reads the documents other applications keep in Meilisearch so NativeDataImportManager can holonize them. A
    /// caller-supplied <see cref="NativeConnection"/> names the server (<c>url</c>, optional <c>apiKey</c>, optional
    /// <c>indexes</c>); each index is a source and each document a record keyed by the index's primary key. The OASIS indexes
    /// are never read. A connection is required.
    /// <para>
    /// Meilisearch pages documents by offset, so documents added or removed while an import runs can shift later pages.
    /// </para>
    /// </summary>
    public partial class MeilisearchOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private const int MaximumNativeIndexes = 1000;
        private const int MaximumNativeImportBytes = 16 * 1024 * 1024;
        private static readonly Regex NativeIndexPattern = new Regex("^[A-Za-z0-9_-]{1,400}$", RegexOptions.CultureInvariant);
        private static readonly string[] NativeConnectionSettings = { "url", "apiKey", "indexes" };
        private static readonly string[] OasisIndexes = { IdxAvatars, IdxDetails, IdxHolons };

        /// <summary>The handler used to reach a caller's server. Replaced in tests; by default it checks every address before connecting.</summary>
        internal Func<HttpMessageHandler> NativeConnectionHandler { get; set; } = NativeConnectionGuard.CreateGuardedHttpHandler;

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.MeilisearchOASIS;

        public string? DescribeNativeConnection(NativeConnection? connection) =>
            connection == null ? null : "meilisearch://" + ParseNativeConnection(connection).Server.Authority.ToLowerInvariant();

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
                    using var listed = await GetNativeAsync(connection!, target.Server, "indexes?limit=" + MaximumNativeIndexes, cancellationToken);
                    if (listed.RootElement.GetProperty("total").GetInt64() > MaximumNativeIndexes)
                        throw new InvalidDataException($"The server has more than {MaximumNativeIndexes} indexes; name the ones to import in 'indexes'.");
                    names = listed.RootElement.GetProperty("results").EnumerateArray()
                        .Select(index => index.GetProperty("uid").GetString()!).Where(IsImportableIndex).ToList();
                }
                result.Result = names.Select(name => new NativeDataSource(name, "index", null)).ToList();
                result.Message = $"{result.Result.Count} Meilisearch indexes.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                OASISErrorHandling.HandleError(ref result, $"Listing Meilisearch indexes failed: {NativeConnectionGuard.Explain(cause)}", cause);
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
                    throw new ArgumentException($"'{sourceName}' is not an importable index of this connection.");
                long offset = 0;
                if (continuationToken != null && !long.TryParse(continuationToken, NumberStyles.None, CultureInfo.InvariantCulture, out offset))
                    throw new ArgumentException("The continuation token is not one this reader issued.");

                using var index = await GetNativeAsync(connection!, target.Server, "indexes/" + sourceName, cancellationToken);
                var primaryKey = index.RootElement.GetProperty("primaryKey").GetString();

                var limit = Math.Min(pageSize, MaximumNativePage);
                using var answer = await GetNativeAsync(connection!, target.Server,
                    $"indexes/{sourceName}/documents?limit={limit}&offset={offset}", cancellationToken);
                var documents = answer.RootElement.GetProperty("results").EnumerateArray().ToList();
                if (documents.Count > 0 && string.IsNullOrEmpty(primaryKey))
                    throw new InvalidDataException("The index holds documents but reports no primary key.");

                var records = documents.Select(document =>
                {
                    var key = document.GetProperty(primaryKey!);
                    return new NativeRecord(sourceName, key.ValueKind == JsonValueKind.String ? key.GetString()! : key.GetRawText(),
                        document.EnumerateObject().ToDictionary(field => field.Name, field => NativeValue(field.Value), StringComparer.Ordinal));
                }).ToList();
                var next = offset + documents.Count;
                var more = documents.Count > 0 && next < answer.RootElement.GetProperty("total").GetInt64();
                result.Result = new NativeRecordPage(records, more ? next.ToString(CultureInfo.InvariantCulture) : null);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                OASISErrorHandling.HandleError(ref result, $"Reading Meilisearch index '{sourceName}' failed: {NativeConnectionGuard.Explain(cause)}", cause);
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

        private async Task<JsonDocument> GetNativeAsync(NativeConnection connection, Uri server, string path, CancellationToken cancellationToken)
        {
            using var http = new HttpClient(NativeConnectionHandler(), disposeHandler: true)
            {
                Timeout = NativeImportOptions.ReadTimeout,
                MaxResponseContentBufferSize = MaximumNativeImportBytes
            };
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(server, path));
            var apiKey = connection.Optional("apiKey");
            if (apiKey != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new InvalidDataException($"Meilisearch answered {(int)response.StatusCode}.");
            return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken));
        }

        private static (Uri Server, List<string> Indexes) ParseNativeConnection(NativeConnection? connection)
        {
            if (connection == null)
                throw new NativeConnectionRefusedException("Meilisearch import needs a connection: url and, usually, apiKey.");
            connection.RequireOnly(NativeConnectionSettings);
            if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server) || server.Scheme != Uri.UriSchemeHttps
                || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                throw new NativeConnectionRefusedException("url must be the https origin of a Meilisearch server; send the key as apiKey.");
            var indexes = (connection.Optional("indexes") ?? "").Split(',').Select(name => name.Trim()).Where(name => name.Length > 0)
                .Distinct(StringComparer.Ordinal).ToList();
            if (indexes.Any(name => !IsImportableIndex(name)))
                throw new NativeConnectionRefusedException("indexes must name Meilisearch indexes, excluding the OASIS ones.");
            return (server, indexes);
        }
    }
}
