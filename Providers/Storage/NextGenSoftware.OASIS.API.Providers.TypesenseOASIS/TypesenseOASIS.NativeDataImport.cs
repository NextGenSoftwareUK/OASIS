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

[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.TypesenseOASIS.UnitTests")]
[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.TypesenseOASIS.IntegrationTests")]

namespace NextGenSoftware.OASIS.API.Providers.TypesenseOASIS
{
    /// <summary>
    /// Reads the documents other applications keep in Typesense so NativeDataImportManager can holonize them. A
    /// caller-supplied <see cref="NativeConnection"/> names the server (<c>url</c>, <c>apiKey</c>, optional
    /// <c>collections</c>); each collection is a source and each document a record keyed by <c>id</c>. The OASIS collections
    /// are never read. A connection is required.
    /// <para>
    /// Typesense pages search results by page number, so documents added or removed while an import runs can shift later pages.
    /// </para>
    /// </summary>
    public partial class TypesenseOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 250;
        private const int MaximumNativeImportBytes = 16 * 1024 * 1024;
        private static readonly Regex NativeIndexPattern = new Regex("^[A-Za-z0-9_-]{1,400}$", RegexOptions.CultureInvariant);
        private static readonly string[] NativeConnectionSettings = { "url", "apiKey", "collections" };
        private static readonly string[] OasisIndexes = { ColAvatars, ColDetails, ColHolons };

        /// <summary>The handler used to reach a caller's server. Replaced in tests; by default it checks every address before connecting.</summary>
        internal Func<HttpMessageHandler> NativeConnectionHandler { get; set; } = NativeConnectionGuard.CreateGuardedHttpHandler;

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.TypesenseOASIS;

        public string? DescribeNativeConnection(NativeConnection? connection) =>
            connection == null ? null : "typesense://" + ParseNativeConnection(connection).Server.Authority.ToLowerInvariant();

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
                    names = listed.RootElement.EnumerateArray()
                        .Select(collection => collection.GetProperty("name").GetString()!).Where(IsImportableIndex).ToList();
                }
                result.Result = names.Select(name => new NativeDataSource(name, "collection", null)).ToList();
                result.Message = $"{result.Result.Count} Typesense collections.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                OASISErrorHandling.HandleError(ref result, $"Listing Typesense collections failed: {NativeConnectionGuard.Explain(cause)}", cause);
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
                long page = 1;
                var limit = Math.Min(pageSize, MaximumNativePage);
                if (continuationToken != null)
                {
                    // The token carries the page size it was issued with: another size would skip or repeat documents.
                    var parts = continuationToken.Split(':');
                    if (parts.Length != 2 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out page) || page < 2
                        || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit < 1 || limit > MaximumNativePage)
                        throw new ArgumentException("The continuation token is not one this reader issued.");
                }

                using var answer = await GetNativeAsync(connection!, target.Server,
                    $"collections/{sourceName}/documents/search?q=*&per_page={limit}&page={page}", cancellationToken);
                // A search cut off by the server's time limit is incomplete, not a page.
                if (answer.RootElement.TryGetProperty("search_cutoff", out var cutoff) && cutoff.ValueKind == JsonValueKind.True)
                    throw new InvalidDataException("Typesense cut the search off before it finished.");
                var records = answer.RootElement.GetProperty("hits").EnumerateArray().Select(hit =>
                {
                    var document = hit.GetProperty("document");
                    return new NativeRecord(sourceName, document.GetProperty("id").GetString()!,
                        document.EnumerateObject().ToDictionary(field => field.Name, field => NativeValue(field.Value), StringComparer.Ordinal));
                }).ToList();
                var more = records.Count > 0 && page * limit < answer.RootElement.GetProperty("found").GetInt64();
                result.Result = new NativeRecordPage(records,
                    more ? (page + 1).ToString(CultureInfo.InvariantCulture) + ":" + limit.ToString(CultureInfo.InvariantCulture) : null);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                OASISErrorHandling.HandleError(ref result, $"Reading Typesense collection '{sourceName}' failed: {NativeConnectionGuard.Explain(cause)}", cause);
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
            var apiKey = connection.Require("apiKey");
            request.Headers.Add("X-TYPESENSE-API-KEY", apiKey);
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new InvalidDataException($"Typesense answered {(int)response.StatusCode}.");
            return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken));
        }

        private static (Uri Server, List<string> Indexes) ParseNativeConnection(NativeConnection? connection)
        {
            if (connection == null)
                throw new NativeConnectionRefusedException("Typesense import needs a connection: url and apiKey.");
            connection.RequireOnly(NativeConnectionSettings);
            if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server) || server.Scheme != Uri.UriSchemeHttps
                || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                throw new NativeConnectionRefusedException("url must be the https origin of a Typesense server; send the key as apiKey.");
            connection.Require("apiKey");
            var indexes = (connection.Optional("collections") ?? "").Split(',').Select(name => name.Trim()).Where(name => name.Length > 0)
                .Distinct(StringComparer.Ordinal).ToList();
            if (indexes.Any(name => !IsImportableIndex(name)))
                throw new NativeConnectionRefusedException("collections must name Typesense collections, excluding the OASIS ones.");
            return (server, indexes);
        }
    }
}
