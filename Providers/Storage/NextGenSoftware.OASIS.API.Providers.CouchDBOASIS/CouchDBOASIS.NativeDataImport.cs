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

[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.CouchDBOASIS.UnitTests")]
[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.CouchDBOASIS.IntegrationTests")]

namespace NextGenSoftware.OASIS.API.Providers.CouchDBOASIS
{
    /// <summary>
    /// Reads the documents other applications keep in CouchDB so NativeDataImportManager can holonize them. A caller-supplied
    /// <see cref="NativeConnection"/> names the server (<c>url</c>, optional <c>username</c> and <c>password</c>, optional
    /// <c>databases</c>); each database is a source and each document a record keyed by <c>_id</c>, paged in key order. System
    /// databases, design documents and the OASIS databases are never read. A connection is required.
    /// </summary>
    public partial class CouchDBOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private const int MaximumNativeResponseBytes = 16 * 1024 * 1024;
        private static readonly Regex NativeDatabasePattern = new Regex("^[a-z][a-z0-9_$()+/-]{0,237}$", RegexOptions.CultureInvariant);
        private static readonly string[] NativeConnectionSettings = { "url", "username", "password", "databases" };
        private static readonly string[] OasisDatabases = { DbAvatars, DbAvatarDetails, DbHolons };

        /// <summary>The handler used to reach a caller's server. Replaced in tests; by default it checks every address before connecting.</summary>
        internal Func<HttpMessageHandler> NativeConnectionHandler { get; set; } = NativeConnectionGuard.CreateGuardedHttpHandler;

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.CouchDBOASIS;

        public string DescribeNativeConnection(NativeConnection connection) =>
            connection == null ? null : "couchdb://" + ParseNativeConnection(connection).Server.Authority.ToLowerInvariant();

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = ParseNativeConnection(connection);
                var names = target.Databases;
                if (names.Count == 0)
                {
                    using var listed = await GetNativeAsync(connection, target.Server, "_all_dbs", cancellationToken);
                    names = listed.RootElement.EnumerateArray().Select(name => name.GetString()).Where(IsImportableDatabase).ToList();
                }
                result.Result = names.Select(name => new NativeDataSource(name, "database", null)).ToList();
                result.Message = $"{result.Result.Count} CouchDB databases.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                OASISErrorHandling.HandleError(ref result, $"Listing CouchDB databases failed: {NativeConnectionGuard.Explain(cause)}", cause);
                result.ErrorCode = cause is NativeConnectionRefusedException ? "NATIVE_IMPORT_UNAVAILABLE" : "NATIVE_IMPORT_LIST_FAILED";
            }
            return result;
        }

        public async Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null, CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<NativeRecordPage>();
            try
            {
                if (pageSize < 1) throw new ArgumentException("Page size must be at least 1.");
                var target = ParseNativeConnection(connection);
                if (!IsImportableDatabase(sourceName) || target.Databases.Count > 0 && !target.Databases.Contains(sourceName, StringComparer.Ordinal))
                    throw new ArgumentException($"'{sourceName}' is not an importable database of this connection.");

                // One extra row is requested: its key is where the next page starts, whatever has been written in between.
                var limit = Math.Min(pageSize, MaximumNativePage);
                var path = Uri.EscapeDataString(sourceName) + "/_all_docs?include_docs=true&limit=" + (limit + 1);
                if (continuationToken != null)
                    path += "&startkey=" + Uri.EscapeDataString(JsonSerializer.Serialize(continuationToken));

                using var answer = await GetNativeAsync(connection, target.Server, path, cancellationToken);
                var rows = answer.RootElement.GetProperty("rows").EnumerateArray().ToList();
                var records = new List<NativeRecord>();
                foreach (var row in rows.Take(limit))
                {
                    var id = row.GetProperty("id").GetString();
                    if (id.StartsWith("_design/", StringComparison.Ordinal)) continue;
                    var document = row.GetProperty("doc");
                    records.Add(new NativeRecord(sourceName, id, document.EnumerateObject()
                        .Where(field => field.Name != "_id" && field.Name != "_rev")
                        .ToDictionary(field => field.Name, field => NativeValue(field.Value), StringComparer.Ordinal)));
                }
                result.Result = new NativeRecordPage(records, rows.Count > limit ? rows[limit].GetProperty("id").GetString() : null);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                OASISErrorHandling.HandleError(ref result, $"Reading CouchDB database '{sourceName}' failed: {NativeConnectionGuard.Explain(cause)}", cause);
                result.ErrorCode = cause is NativeConnectionRefusedException ? "NATIVE_IMPORT_UNAVAILABLE" : "NATIVE_IMPORT_READ_FAILED";
            }
            return result;
        }

        private static bool IsNativeFailure(Exception cause, CancellationToken cancellationToken) =>
            cause is InvalidOperationException or InvalidDataException or ArgumentException or HttpRequestException or JsonException
                or KeyNotFoundException || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

        private static bool IsImportableDatabase(string name) =>
            name != null && NativeDatabasePattern.IsMatch(name) && !OasisDatabases.Contains(name, StringComparer.Ordinal);

        /// <summary>Numbers keep integer or decimal precision; nested objects and arrays stay as their JSON text.</summary>
        private static object NativeValue(JsonElement value) => value.ValueKind switch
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
                MaxResponseContentBufferSize = MaximumNativeResponseBytes
            };
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(server, path));
            var username = connection.Optional("username");
            if (username != null)
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                    Convert.ToBase64String(Encoding.UTF8.GetBytes(username + ":" + connection.Require("password"))));
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new InvalidDataException($"CouchDB answered {(int)response.StatusCode}.");
            return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken));
        }

        private static (Uri Server, List<string> Databases) ParseNativeConnection(NativeConnection connection)
        {
            if (connection == null)
                throw new NativeConnectionRefusedException("CouchDB import needs a connection: url and, usually, username and password.");
            connection.RequireOnly(NativeConnectionSettings);
            if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server) || !(server.Scheme == Uri.UriSchemeHttps || server.Scheme == Uri.UriSchemeHttp && NativeConnectionGuard.AllowPrivate)
                || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                throw new NativeConnectionRefusedException("url must be the https origin of a CouchDB server; send credentials as username and password.");
            if (connection.Optional("password") != null && connection.Optional("username") == null)
                throw new NativeConnectionRefusedException("A password needs a username.");
            var databases = (connection.Optional("databases") ?? "").Split(',').Select(name => name.Trim()).Where(name => name.Length > 0)
                .Distinct(StringComparer.Ordinal).ToList();
            if (databases.Any(name => !IsImportableDatabase(name)))
                throw new NativeConnectionRefusedException("databases must name CouchDB databases, excluding system and OASIS databases.");
            return (server, databases);
        }
    }
}
