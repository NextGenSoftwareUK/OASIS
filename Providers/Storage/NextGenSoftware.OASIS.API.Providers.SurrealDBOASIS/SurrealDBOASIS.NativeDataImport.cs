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

[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS.UnitTests")]
[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS.IntegrationTests")]

namespace NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS
{
    /// <summary>
    /// Reads the records other applications keep in SurrealDB 2 so NativeDataImportManager can holonize them. A
    /// caller-supplied <see cref="NativeConnection"/> names the server (<c>url</c>, <c>namespace</c>, <c>database</c>,
    /// <c>username</c>, <c>password</c>, optional <c>tables</c>); each table is a source and each record keyed by its record
    /// id. Only <c>INFO FOR DB</c> and <c>SELECT</c> are sent, with table names checked first. The OASIS tables are never read.
    /// <para>
    /// Pages are taken by offset in id order, so records added or removed while an import runs can shift later pages.
    /// </para>
    /// </summary>
    public partial class SurrealDBOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private const int MaximumNativeImportBytes = 16 * 1024 * 1024;
        private static readonly Regex NativeIndexPattern = new Regex("^[A-Za-z_][A-Za-z0-9_]{0,254}$", RegexOptions.CultureInvariant);
        private static readonly string[] NativeConnectionSettings = { "url", "namespace", "database", "username", "password", "tables" };
        private static readonly string[] OasisIndexes = { "oasis_avatars", "oasis_avatar_details", "oasis_holons" };

        /// <summary>The handler used to reach a caller's server. Replaced in tests; by default it checks every address before connecting.</summary>
        internal Func<HttpMessageHandler> NativeConnectionHandler { get; set; } = NativeConnectionGuard.CreateGuardedHttpHandler;

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.SurrealDBOASIS;

        public string? DescribeNativeConnection(NativeConnection? connection) =>
            connection == null ? null : "surrealdb://" + ParseNativeConnection(connection).Server.Authority.ToLowerInvariant() + "/" + connection.Require("namespace") + "/" + connection.Require("database");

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
                    using var info = await QueryNativeAsync(connection!, target.Server, "INFO FOR DB;", cancellationToken);
                    names = info.RootElement[0].GetProperty("result").GetProperty("tables").EnumerateObject()
                        .Select(table => table.Name).Where(IsImportableIndex).OrderBy(name => name, StringComparer.Ordinal).ToList();
                }
                result.Result = names.Select(name => new NativeDataSource(name, "table", null)).ToList();
                result.Message = $"{result.Result.Count} SurrealDB tables.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                OASISErrorHandling.HandleError(ref result, $"Listing SurrealDB tables failed: {NativeConnectionGuard.Explain(cause)}", cause);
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
                    throw new ArgumentException($"'{sourceName}' is not an importable table of this connection.");
                long offset = 0;
                if (continuationToken != null && !long.TryParse(continuationToken, NumberStyles.None, CultureInfo.InvariantCulture, out offset))
                    throw new ArgumentException("The continuation token is not one this reader issued.");
                var limit = Math.Min(pageSize, MaximumNativePage);
                // The table name passed the identifier pattern above, so it cannot carry query text.
                using var answer = await QueryNativeAsync(connection!, target.Server,
                    $"SELECT * FROM `{sourceName}` ORDER BY id LIMIT {limit} START {offset.ToString(CultureInfo.InvariantCulture)};", cancellationToken);
                var records = answer.RootElement[0].GetProperty("result").EnumerateArray().Select(record =>
                    new NativeRecord(sourceName, record.GetProperty("id").GetString()!,
                        record.EnumerateObject().Where(field => field.Name != "id")
                            .ToDictionary(field => field.Name, field => NativeValue(field.Value), StringComparer.Ordinal))).ToList();
                result.Result = new NativeRecordPage(records,
                    records.Count == limit ? (offset + limit).ToString(CultureInfo.InvariantCulture) : null);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                OASISErrorHandling.HandleError(ref result, $"Reading SurrealDB table '{sourceName}' failed: {NativeConnectionGuard.Explain(cause)}", cause);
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

        private async Task<JsonDocument> QueryNativeAsync(NativeConnection connection, Uri server, string statement, CancellationToken cancellationToken)
        {
            using var http = new HttpClient(NativeConnectionHandler(), disposeHandler: true)
            {
                Timeout = NativeImportOptions.ReadTimeout,
                MaxResponseContentBufferSize = MaximumNativeImportBytes
            };
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(server, "sql"))
            { Content = new StringContent(statement, System.Text.Encoding.UTF8, "text/plain") };
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(connection.Require("username") + ":" + connection.Require("password"))));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.Add("surreal-ns", connection.Require("namespace"));
            request.Headers.Add("surreal-db", connection.Require("database"));
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new InvalidDataException($"SurrealDB answered {(int)response.StatusCode}.");
            var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken));
            // A statement can fail inside a 200 response.
            if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() != 1
                || document.RootElement[0].GetProperty("status").GetString() != "OK")
            {
                document.Dispose();
                throw new InvalidDataException("SurrealDB did not complete the statement.");
            }
            return document;
        }

        private static (Uri Server, List<string> Indexes) ParseNativeConnection(NativeConnection? connection)
        {
            if (connection == null)
                throw new NativeConnectionRefusedException("SurrealDB import needs a connection: url, namespace, database, username and password.");
            connection.RequireOnly(NativeConnectionSettings);
            if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server) || server.Scheme != Uri.UriSchemeHttps
                || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                throw new NativeConnectionRefusedException("url must be the https origin of a SurrealDB server; send credentials as username and password.");
            foreach (var required in new[] { "namespace", "database", "username", "password" }) connection.Require(required);
            foreach (var scope in new[] { "namespace", "database" })
                if (!NativeIndexPattern.IsMatch(connection.Require(scope)))
                    throw new NativeConnectionRefusedException("namespace and database must be simple SurrealDB names.");
            var indexes = (connection.Optional("tables") ?? "").Split(',').Select(name => name.Trim()).Where(name => name.Length > 0)
                .Distinct(StringComparer.Ordinal).ToList();
            if (indexes.Any(name => !IsImportableIndex(name)))
                throw new NativeConnectionRefusedException("tables must name SurrealDB tables, excluding the OASIS ones.");
            return (server, indexes);
        }
    }
}
