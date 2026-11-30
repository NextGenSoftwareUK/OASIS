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

[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.WeaviateOASIS.UnitTests")]
[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.WeaviateOASIS.IntegrationTests")]

namespace NextGenSoftware.OASIS.API.Providers.WeaviateOASIS
{
    /// <summary>
    /// Reads the objects other applications keep in Weaviate so NativeDataImportManager can holonize them. A caller-supplied
    /// <see cref="NativeConnection"/> names the server (<c>url</c>, optional <c>apiKey</c>, optional <c>classes</c>); each
    /// class is a source and each object a record keyed by its id, paged with Weaviate's <c>after</c> cursor. Records hold
    /// the object's properties, not its vectors. The OASIS classes are never read. A connection is required.
    /// </summary>
    public partial class WeaviateOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private const int MaximumNativeImportBytes = 16 * 1024 * 1024;
        private static readonly Regex NativeIndexPattern = new Regex("^[A-Z][_0-9A-Za-z]{0,254}$", RegexOptions.CultureInvariant);
        private static readonly string[] NativeConnectionSettings = { "url", "apiKey", "classes" };
        private static readonly string[] OasisIndexes = { "OasisAvatar", "OasisAvatarDetail", "OasisHolon" };

        /// <summary>The handler used to reach a caller's server. Replaced in tests; by default it checks every address before connecting.</summary>
        internal Func<HttpMessageHandler> NativeConnectionHandler { get; set; } = NativeConnectionGuard.CreateGuardedHttpHandler;

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.WeaviateOASIS;

        public string? DescribeNativeConnection(NativeConnection? connection) =>
            connection == null ? null : "weaviate://" + ParseNativeConnection(connection).Server.Authority.ToLowerInvariant();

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
                    using var schema = await GetNativeAsync(connection!, target.Server, "v1/schema", cancellationToken);
                    names = schema.RootElement.GetProperty("classes").EnumerateArray()
                        .Select(type => type.GetProperty("class").GetString()!).Where(IsImportableIndex)
                        .OrderBy(name => name, StringComparer.Ordinal).ToList();
                }
                result.Result = names.Select(name => new NativeDataSource(name, "class", null)).ToList();
                result.Message = $"{result.Result.Count} Weaviate classes.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                OASISErrorHandling.HandleError(ref result, $"Listing Weaviate classes failed: {NativeConnectionGuard.Explain(cause)}", cause);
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
                    throw new ArgumentException($"'{sourceName}' is not an importable class of this connection.");
                Guid after = Guid.Empty;
                if (continuationToken != null && !Guid.TryParse(continuationToken, out after))
                    throw new ArgumentException("The continuation token is not one this reader issued.");
                var limit = Math.Min(pageSize, MaximumNativePage);
                using var answer = await GetNativeAsync(connection!, target.Server,
                    $"v1/objects?class={sourceName}&limit={limit}" + (continuationToken == null ? "" : $"&after={after:D}"), cancellationToken);
                var records = answer.RootElement.GetProperty("objects").EnumerateArray().Select(item =>
                {
                    var fields = item.TryGetProperty("properties", out var properties) && properties.ValueKind == JsonValueKind.Object
                        ? properties.EnumerateObject().ToDictionary(field => field.Name, field => NativeValue(field.Value), StringComparer.Ordinal)
                        : new Dictionary<string, object?>(StringComparer.Ordinal);
                    return new NativeRecord(sourceName, item.GetProperty("id").GetString()!, fields);
                }).ToList();
                result.Result = new NativeRecordPage(records, records.Count == limit ? records[^1].NativeKey : null);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                OASISErrorHandling.HandleError(ref result, $"Reading Weaviate class '{sourceName}' failed: {NativeConnectionGuard.Explain(cause)}", cause);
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
                throw new InvalidDataException($"Weaviate answered {(int)response.StatusCode}.");
            return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken));
        }

        private static (Uri Server, List<string> Indexes) ParseNativeConnection(NativeConnection? connection)
        {
            if (connection == null)
                throw new NativeConnectionRefusedException("Weaviate import needs a connection: url and, usually, apiKey.");
            connection.RequireOnly(NativeConnectionSettings);
            if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server) || server.Scheme != Uri.UriSchemeHttps
                || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                throw new NativeConnectionRefusedException("url must be the https origin of a Weaviate server; send the key as apiKey.");
            var indexes = (connection.Optional("classes") ?? "").Split(',').Select(name => name.Trim()).Where(name => name.Length > 0)
                .Distinct(StringComparer.Ordinal).ToList();
            if (indexes.Any(name => !IsImportableIndex(name)))
                throw new NativeConnectionRefusedException("classes must name Weaviate classes, excluding the OASIS ones.");
            return (server, indexes);
        }
    }
}
