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

namespace NextGenSoftware.OASIS.API.Providers.CouchbaseOASIS
{
    /// <summary>
    /// Native data import from a caller's Couchbase bucket through its query service. Each collection is a source (named
    /// scope.collection) and each document a record keyed by its document key, paged in key order. Only read-only SELECT
    /// statements are sent. The "oasis" bucket is never read. There is no configured store.
    /// </summary>
    public partial class CouchbaseOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private static readonly string[] NativeConnectionSettings = { "url", "username", "password", "bucket", "collections" };
        private static readonly Regex NativeName = new Regex("^[A-Za-z0-9_%-]{1,251}$", RegexOptions.CultureInvariant);

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.CouchbaseOASIS;

        public string DescribeNativeConnection(NativeConnection connection)
        {
            if (connection == null) return null!;
            var target = NativeTarget.Parse(connection);
            return "couchbase://" + target.Server.Authority.ToLowerInvariant() + "/" + target.Bucket;
        }

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                using var answer = await QueryNativeAsync(target, connection,
                    "SELECT RAW `scope` || '.' || name FROM system:keyspaces WHERE `bucket` = $1", new object[] { target.Bucket },
                    cancellationToken).ConfigureAwait(false);
                result.Result = answer.RootElement.GetProperty("results").EnumerateArray().Select(row => row.GetString()!)
                    .Where(target.Allows).OrderBy(name => name, StringComparer.Ordinal)
                    .Select(name => new NativeDataSource(name, "collection", null)).ToList();
                result.Message = $"{result.Result.Count} collections in bucket {target.Bucket}.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, "Listing Couchbase collections failed", "NATIVE_IMPORT_LIST_FAILED");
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
                var parts = sourceName.Split('.');
                var limit = Math.Min(pageSize, MaximumNativePage);
                // Names were validated above; the cursor is a parameter. One extra row says whether there is another page.
                using var answer = await QueryNativeAsync(target, connection,
                    $"SELECT META(d).id AS id, d AS doc FROM `{target.Bucket}`.`{parts[0]}`.`{parts[1]}` AS d" +
                    (continuationToken == null ? "" : " WHERE META(d).id > $1") + $" ORDER BY META(d).id LIMIT {limit + 1}",
                    continuationToken == null ? Array.Empty<object>() : new object[] { continuationToken }, cancellationToken)
                    .ConfigureAwait(false);
                var rows = answer.RootElement.GetProperty("results").EnumerateArray().ToList();
                var records = rows.Take(limit).Select(row =>
                {
                    var document = row.GetProperty("doc");
                    var fields = document.ValueKind == JsonValueKind.Object
                        ? document.EnumerateObject().ToDictionary(field => field.Name, field => NativeValue(field.Value), StringComparer.Ordinal)
                        : new Dictionary<string, object>(StringComparer.Ordinal) { ["value"] = NativeValue(document) };
                    return new NativeRecord(sourceName, row.GetProperty("id").GetString()!, fields);
                }).ToList();
                result.Result = new NativeRecordPage(records, rows.Count > limit ? records[^1].NativeKey : null!);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, $"Reading Couchbase collection '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        private static async Task<JsonDocument> QueryNativeAsync(NativeTarget target, NativeConnection connection, string statement,
            object[] arguments, CancellationToken cancellationToken)
        {
            var username = connection.Require("username");
            var password = connection.Require("password");
            await NativeConnectionGuard.EnsurePublicHostAsync(target.Server.DnsSafeHost, cancellationToken).ConfigureAwait(false);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = target.Server, Timeout = NativeImportOptions.ReadTimeout, MaxResponseContentBufferSize = 32 * 1024 * 1024
            };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes(username + ":" + password)));
            var body = new Dictionary<string, object> { ["statement"] = statement, ["readonly"] = true, ["scan_consistency"] = "request_plus" };
            if (arguments.Length > 0) body["args"] = arguments;
            using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var response = await client.PostAsync("query/service", content, cancellationToken).ConfigureAwait(false);
            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new InvalidDataException($"Couchbase answered {(int)response.StatusCode}.");
            var document = JsonDocument.Parse(bytes);
            if (!document.RootElement.TryGetProperty("status", out var status) || status.GetString() != "success")
            {
                document.Dispose();
                throw new InvalidDataException("The Couchbase query did not succeed.");
            }
            return document;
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

        private sealed record NativeTarget(Uri Server, string Bucket, string[] Collections)
        {
            public bool Allows(string name)
            {
                var parts = name?.Split('.');
                return parts is { Length: 2 } && NativeName.IsMatch(parts[0]) && NativeName.IsMatch(parts[1])
                    && (Collections.Length == 0 || Collections.Contains(name, StringComparer.Ordinal));
            }

            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("Couchbase native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server)
                    || !(server.Scheme == Uri.UriSchemeHttps || server.Scheme == Uri.UriSchemeHttp && NativeConnectionGuard.AllowPrivate)
                    || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                    throw new NativeConnectionRefusedException("url must be the https origin of a Couchbase query service.");
                var bucket = connection.Require("bucket");
                if (!System.Text.RegularExpressions.Regex.IsMatch(bucket, "^[A-Za-z0-9_.%-]{1,100}$")
                    || bucket.Equals("oasis", StringComparison.OrdinalIgnoreCase))
                    throw new NativeConnectionRefusedException("bucket must name another application's bucket.");
                return new NativeTarget(server, bucket,
                    (connection.Optional("collections") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }
    }
}
