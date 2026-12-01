#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.SolrOASIS.UnitTests")]
[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.SolrOASIS.IntegrationTests")]

namespace NextGenSoftware.OASIS.API.Providers.SolrOASIS
{
    /// <summary>
    /// Reads the documents other applications keep in Solr so NativeDataImportManager can holonize them. A caller-supplied
    /// <see cref="NativeConnection"/> names the server (<c>url</c>, optional <c>username</c> and <c>password</c>, optional
    /// <c>collections</c>); each collection (SolrCloud) or core (standalone) is a source and each document a record keyed by
    /// the schema's unique key, paged with Solr's cursor over that key. Only stored fields come back. The OASIS collections
    /// are never read. A connection is required.
    /// </summary>
    public partial class SolrOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private const int MaximumNativeImportBytes = 16 * 1024 * 1024;
        private static readonly Regex NativeCollectionPattern = new Regex("^[A-Za-z0-9_][A-Za-z0-9_.-]{0,254}$", RegexOptions.CultureInvariant);
        private static readonly Regex NativeKeyFieldPattern = new Regex("^[A-Za-z_][A-Za-z0-9_.-]{0,254}$", RegexOptions.CultureInvariant);
        private static readonly string[] NativeConnectionSettings = { "url", "username", "password", "collections" };
        private static readonly string[] OasisCollections = { ColAvatars, ColDetails, ColHolons };

        /// <summary>The handler used to reach a caller's server. Replaced in tests; by default it checks every address before connecting.</summary>
        internal Func<HttpMessageHandler> NativeConnectionHandler { get; set; } = NativeConnectionGuard.CreateGuardedHttpHandler;

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.SolrOASIS;

        public string? DescribeNativeConnection(NativeConnection? connection) =>
            connection == null ? null : "solr://" + ParseNativeConnection(connection).Server.Authority.ToLowerInvariant();

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection? connection = null,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = ParseNativeConnection(connection);
                var names = target.Collections;
                if (names.Count == 0)
                {
                    using var system = await GetNativeAsync(connection!, target.Server, "solr/admin/info/system?wt=json", cancellationToken);
                    if (system.RootElement.GetProperty("mode").GetString() == "solrcloud")
                    {
                        using var listed = await GetNativeAsync(connection!, target.Server, "solr/admin/collections?action=LIST&wt=json", cancellationToken);
                        names = listed.RootElement.GetProperty("collections").EnumerateArray().Select(name => name.GetString()!).ToList();
                    }
                    else
                    {
                        using var listed = await GetNativeAsync(connection!, target.Server, "solr/admin/cores?action=STATUS&indexInfo=false&wt=json", cancellationToken);
                        names = listed.RootElement.GetProperty("status").EnumerateObject().Select(core => core.Name).ToList();
                    }
                    names = names.Where(IsImportableCollection).OrderBy(name => name, StringComparer.Ordinal).ToList();
                }
                result.Result = names.Select(name => new NativeDataSource(name, "collection", null)).ToList();
                result.Message = $"{result.Result.Count} Solr collections.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                OASISErrorHandling.HandleError(ref result, $"Listing Solr collections failed: {NativeConnectionGuard.Explain(cause)}", cause);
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
                if (!IsImportableCollection(sourceName) || target.Collections.Count > 0 && !target.Collections.Contains(sourceName, StringComparer.Ordinal))
                    throw new ArgumentException($"'{sourceName}' is not an importable collection of this connection.");

                using var schema = await GetNativeAsync(connection!, target.Server, $"solr/{sourceName}/schema/uniquekey?wt=json", cancellationToken);
                var keyField = schema.RootElement.GetProperty("uniqueKey").GetString();
                if (keyField == null || !NativeKeyFieldPattern.IsMatch(keyField))
                    throw new InvalidDataException("The collection reports no usable unique key.");

                var cursor = continuationToken ?? "*";
                using var answer = await GetNativeAsync(connection!, target.Server,
                    $"solr/{sourceName}/select?q=*:*&wt=json&sort={Uri.EscapeDataString(keyField + " asc")}" +
                    $"&rows={Math.Min(pageSize, MaximumNativePage)}&cursorMark={Uri.EscapeDataString(cursor)}", cancellationToken);
                // A partial (timed-out or shard-tolerant) answer must not be mistaken for a complete page.
                if (answer.RootElement.TryGetProperty("responseHeader", out var header)
                    && header.TryGetProperty("partialResults", out var partial) && partial.ValueKind != JsonValueKind.False)
                    throw new InvalidDataException("Solr returned partial results.");

                var records = answer.RootElement.GetProperty("response").GetProperty("docs").EnumerateArray().Select(document =>
                {
                    var key = document.GetProperty(keyField);
                    return new NativeRecord(sourceName, key.ValueKind == JsonValueKind.String ? key.GetString()! : key.GetRawText(),
                        document.EnumerateObject().Where(field => field.Name != "_version_")
                            .ToDictionary(field => field.Name, field => NativeValue(field.Value), StringComparer.Ordinal));
                }).ToList();
                var next = answer.RootElement.GetProperty("nextCursorMark").GetString();
                result.Result = new NativeRecordPage(records, records.Count > 0 && next != cursor ? next : null);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                OASISErrorHandling.HandleError(ref result, $"Reading Solr collection '{sourceName}' failed: {NativeConnectionGuard.Explain(cause)}", cause);
                result.ErrorCode = cause is NativeConnectionRefusedException ? "NATIVE_IMPORT_UNAVAILABLE" : "NATIVE_IMPORT_READ_FAILED";
            }
            return result;
        }

        private static bool IsNativeFailure(Exception cause, CancellationToken cancellationToken) =>
            cause is InvalidOperationException or InvalidDataException or ArgumentException or HttpRequestException or JsonException
                or KeyNotFoundException || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

        private static bool IsImportableCollection(string name) =>
            name != null && NativeCollectionPattern.IsMatch(name) && !OasisCollections.Contains(name, StringComparer.Ordinal);

        /// <summary>Numbers keep integer or decimal precision; multi-valued and nested fields stay as their JSON text.</summary>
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
            var username = connection.Optional("username");
            if (username != null)
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                    Convert.ToBase64String(Encoding.UTF8.GetBytes(username + ":" + connection.Require("password"))));
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new InvalidDataException($"Solr answered {(int)response.StatusCode}.");
            return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken));
        }

        private static (Uri Server, List<string> Collections) ParseNativeConnection(NativeConnection? connection)
        {
            if (connection == null)
                throw new NativeConnectionRefusedException("Solr import needs a connection: url and, usually, username and password.");
            connection.RequireOnly(NativeConnectionSettings);
            if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server) || server.Scheme != Uri.UriSchemeHttps
                || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                throw new NativeConnectionRefusedException("url must be the https origin of a Solr server; send credentials as username and password.");
            if (connection.Optional("password") != null && connection.Optional("username") == null)
                throw new NativeConnectionRefusedException("A password needs a username.");
            var collections = (connection.Optional("collections") ?? "").Split(',').Select(name => name.Trim()).Where(name => name.Length > 0)
                .Distinct(StringComparer.Ordinal).ToList();
            if (collections.Any(name => !IsImportableCollection(name)))
                throw new NativeConnectionRefusedException("collections must name Solr collections, excluding the OASIS ones.");
            return (server, collections);
        }
    }
}
