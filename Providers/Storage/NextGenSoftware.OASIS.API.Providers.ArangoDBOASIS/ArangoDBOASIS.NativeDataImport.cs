#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.ArangoDBOASIS
{
    /// <summary>
    /// Native data import: reads another application's ArangoDB collections from a caller-supplied connection. Each
    /// collection is a source and each document a record keyed by _key. There is no configured demo store.
    /// </summary>
    public partial class ArangoDBOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private const int MaximumNativeResponseBytes = 16 * 1024 * 1024;
        private static readonly string[] NativeConnectionSettings = { "url", "database", "username", "password", "collections" };
        private static readonly string[] OasisCollections = { ColAvatars, ColDetails, ColHolons };
        private static readonly Regex NativeNamePattern = new Regex("^[A-Za-z][A-Za-z0-9_-]{0,255}$", RegexOptions.CultureInvariant);

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.ArangoDBOASIS;

        public string DescribeNativeConnection(NativeConnection connection)
        {
            if (connection == null) return null!;
            var target = NativeTarget.Parse(connection);
            return $"arangodb://{target.Server.Authority.ToLowerInvariant()}/{target.Database}";
        }

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                using var listed = await SendNativeAsync(target, connection, HttpMethod.Get, "_api/collection", null, cancellationToken)
                    .ConfigureAwait(false);
                var names = listed.RootElement.GetProperty("result").EnumerateArray()
                    .Where(item => !item.GetProperty("isSystem").GetBoolean())
                    .Select(item => item.GetProperty("name").GetString()!)
                    .Where(target.Allows).OrderBy(name => name, StringComparer.Ordinal).ToList();
                var sources = new List<NativeDataSource>();
                foreach (var name in names)
                {
                    using var count = await SendNativeAsync(target, connection, HttpMethod.Get,
                        "_api/collection/" + Uri.EscapeDataString(name) + "/count", null, cancellationToken).ConfigureAwait(false);
                    sources.Add(new NativeDataSource(name, "collection", count.RootElement.GetProperty("count").GetInt64()));
                }
                result.Result = sources;
                result.Message = $"{sources.Count} ArangoDB collections in database '{target.Database}'.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, "Listing ArangoDB collections failed", "NATIVE_IMPORT_LIST_FAILED");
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
                    throw new ArgumentException($"'{sourceName}' is not an importable collection of this connection.");
                var limit = Math.Min(pageSize, MaximumNativePage);
                // One fixed read-only query; values are bound. One extra document says whether another page follows.
                var query = JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    ["query"] = "FOR d IN @@collection FILTER d._key > @after SORT d._key LIMIT @take RETURN d",
                    ["bindVars"] = new Dictionary<string, object>
                        { ["@collection"] = sourceName, ["after"] = continuationToken ?? "", ["take"] = limit + 1 },
                    ["batchSize"] = limit + 1
                });
                using var answer = await SendNativeAsync(target, connection, HttpMethod.Post, "_api/cursor", query, cancellationToken)
                    .ConfigureAwait(false);
                if (answer.RootElement.GetProperty("hasMore").GetBoolean())
                    throw new InvalidDataException("ArangoDB split a bounded page into several batches.");
                var documents = answer.RootElement.GetProperty("result").EnumerateArray().ToList();
                var records = documents.Take(limit).Select(document => new NativeRecord(sourceName, document.GetProperty("_key").GetString()!,
                    document.EnumerateObject().Where(field => field.Name is not ("_key" or "_id" or "_rev"))
                        .ToDictionary(field => field.Name, field => NativeValue(field.Value), StringComparer.Ordinal))).ToList();
                result.Result = new NativeRecordPage(records, documents.Count > limit ? records[^1].NativeKey : null!);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, $"Reading ArangoDB collection '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        private static async Task<JsonDocument> SendNativeAsync(NativeTarget target, NativeConnection connection, HttpMethod method,
            string path, string? body, CancellationToken cancellationToken)
        {
            await NativeConnectionGuard.EnsurePublicHostAsync(target.Server.DnsSafeHost, cancellationToken).ConfigureAwait(false);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                Timeout = NativeImportOptions.ReadTimeout,
                MaxResponseContentBufferSize = MaximumNativeResponseBytes
            };
            using var request = new HttpRequestMessage(method,
                new Uri(target.Server, "_db/" + Uri.EscapeDataString(target.Database) + "/" + path));
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes(connection.Require("username") + ":" + connection.Require("password"))));
            if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new InvalidDataException($"ArangoDB answered {(int)response.StatusCode}.");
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
                or KeyNotFoundException || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

        private static void NativeFailure<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
        {
            var message = NativeConnectionGuard.Explain(cause);
            message = connection?.Redact(message, "password") ?? message;
            var refused = cause is NativeConnectionRefusedException;
            OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
            result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
        }

        private sealed record NativeTarget(Uri Server, string Database, string[] Collections)
        {
            public bool Allows(string name) => NativeNamePattern.IsMatch(name)
                && !(Database == Db && OasisCollections.Contains(name, StringComparer.Ordinal))
                && (Collections.Length == 0 || Collections.Contains(name, StringComparer.Ordinal));

            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("ArangoDB native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server)
                    || !(server.Scheme == Uri.UriSchemeHttps || server.Scheme == Uri.UriSchemeHttp && NativeConnectionGuard.AllowPrivate)
                    || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                    throw new NativeConnectionRefusedException("url must be the https origin of an ArangoDB server; send credentials as username and password.");
                var database = connection.Require("database");
                if (!NativeNamePattern.IsMatch(database))
                    throw new NativeConnectionRefusedException("database must name an ArangoDB database other than _system.");
                var collections = (connection.Optional("collections") ?? "")
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                return new NativeTarget(server, database, collections);
            }
        }
    }
}
