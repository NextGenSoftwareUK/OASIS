#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.RavenDBOASIS
{
    /// <summary>
    /// Native data import from another application's RavenDB database with a caller-supplied connection. Each collection is a
    /// source and each document a record keyed by its id. Only document and statistics reads are sent, so no index is ever
    /// created. The "oasis" database is never read. There is no configured store.
    /// </summary>
    public partial class RavenDBOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private const int NativeScanSize = 512;
        private static readonly string[] NativeConnectionSettings = { "url", "database", "collections", "certificate", "certificatePassword" };
        private static readonly Regex NativeDatabase = new Regex("^[A-Za-z0-9_.-]{1,128}$", RegexOptions.CultureInvariant);

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.RavenDBOASIS;

        public string DescribeNativeConnection(NativeConnection connection)
        {
            if (connection == null) return null!;
            var target = NativeTarget.Parse(connection);
            return "ravendb://" + target.Server.Authority.ToLowerInvariant() + "/" + target.Database;
        }

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                using var answer = await GetNativeAsync(client, "collections/stats", cancellationToken).ConfigureAwait(false);
                result.Result = answer.RootElement.GetProperty("Collections").EnumerateObject()
                    .Where(collection => target.Allows(collection.Name)).OrderBy(collection => collection.Name, StringComparer.Ordinal)
                    .Select(collection => new NativeDataSource(collection.Name, "collection", collection.Value.GetInt64())).ToList();
                result.Message = $"{result.Result.Count} collections.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, "Listing RavenDB collections failed", "NATIVE_IMPORT_LIST_FAILED");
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
                using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                var records = new List<NativeRecord>();
                var after = continuationToken;
                // Documents are read in id order across the database and kept when they belong to the collection, so the
                // cursor stays stable while documents change and the server never has to build an index.
                while (true)
                {
                    using var answer = await GetNativeAsync(client, "docs?startsWith=&pageSize=" + NativeScanSize +
                        (after == null ? "" : "&startAfter=" + Uri.EscapeDataString(after)), cancellationToken).ConfigureAwait(false);
                    var documents = answer.RootElement.GetProperty("Results").EnumerateArray().ToList();
                    foreach (var document in documents)
                    {
                        var metadata = document.GetProperty("@metadata");
                        var id = metadata.GetProperty("@id").GetString()!;
                        after = id;
                        if (!metadata.TryGetProperty("@collection", out var collection) || collection.GetString() != sourceName) continue;
                        records.Add(new NativeRecord(sourceName, id, document.EnumerateObject()
                            .Where(field => field.Name != "@metadata")
                            .ToDictionary(field => field.Name, field => NativeValue(field.Value), StringComparer.Ordinal)));
                        if (records.Count == limit) break;
                    }
                    if (records.Count == limit) break;
                    if (documents.Count < NativeScanSize) { after = null; break; }
                }
                result.Result = new NativeRecordPage(records, records.Count == limit ? after! : null!);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, $"Reading RavenDB collection '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        private static async Task<HttpClient> ConnectNativeAsync(NativeTarget target, NativeConnection connection,
            CancellationToken cancellationToken)
        {
            await NativeConnectionGuard.EnsurePublicHostAsync(target.Server.DnsSafeHost, cancellationToken).ConfigureAwait(false);
            var handler = (SocketsHttpHandler)NativeConnectionGuard.CreateGuardedHttpHandler();
            var certificate = connection.Optional("certificate");
            if (certificate != null)
            {
                var loaded = X509CertificateLoader.LoadPkcs12(Convert.FromBase64String(certificate), connection.Optional("certificatePassword"));
                handler.SslOptions.ClientCertificates = new X509CertificateCollection { loaded };
            }
            return new HttpClient(handler)
            {
                BaseAddress = new Uri(target.Server, "databases/" + target.Database + "/"),
                Timeout = NativeImportOptions.ReadTimeout, MaxResponseContentBufferSize = 32 * 1024 * 1024
            };
        }

        private static async Task<JsonDocument> GetNativeAsync(HttpClient client, string path, CancellationToken cancellationToken)
        {
            using var response = await client.GetAsync(path, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new InvalidDataException($"RavenDB answered {(int)response.StatusCode}.");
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
                or KeyNotFoundException or FormatException or CryptographicException
            || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

        private static void NativeFailure<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
        {
            var message = NativeConnectionGuard.Explain(cause);
            message = connection?.Redact(message, "certificate", "certificatePassword") ?? message;
            var refused = cause is NativeConnectionRefusedException;
            OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
            result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
        }

        private sealed record NativeTarget(Uri Server, string Database, string[] Collections)
        {
            public bool Allows(string name) => !string.IsNullOrEmpty(name) && !name.StartsWith("@", StringComparison.Ordinal)
                && (Collections.Length == 0 || Collections.Contains(name, StringComparer.Ordinal));

            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("RavenDB native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server)
                    || !(server.Scheme == Uri.UriSchemeHttps || server.Scheme == Uri.UriSchemeHttp && NativeConnectionGuard.AllowPrivate)
                    || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                    throw new NativeConnectionRefusedException("url must be the https origin of a RavenDB server.");
                var database = connection.Require("database");
                if (!NativeDatabase.IsMatch(database) || database.Equals("oasis", StringComparison.OrdinalIgnoreCase))
                    throw new NativeConnectionRefusedException("database must name another application's database.");
                return new NativeTarget(server, database,
                    (connection.Optional("collections") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }
    }
}
