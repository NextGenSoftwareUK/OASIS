#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MilvusOASIS
{
    /// <summary>
    /// Native data import over the Milvus REST v2 API (Milvus and Zilliz Cloud) with a caller-supplied connection.
    /// Each collection is a source and each entity a record keyed by its primary key. Only list, describe and query
    /// requests are sent. There is no configured store.
    /// </summary>
    public static class MilvusNativeImportReader
    {
        private const int MaximumNativePage = 100;
        private static readonly string[] Settings = { "endpoint", "token", "database", "collections" };
        private static readonly Regex Name = new Regex("^[A-Za-z_][A-Za-z0-9_]{0,254}$", RegexOptions.CultureInvariant);

        public static string Describe(NativeConnection connection)
        {
            if (connection == null) return null!;
            var target = Target.Parse(connection);
            return "milvus://" + target.Endpoint.Authority.ToLowerInvariant() + "/" + (target.Database ?? "default");
        }

        public static async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListAsync(NativeConnection? connection, CancellationToken cancellationToken)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = Target.Require(connection);
                using var client = await ConnectAsync(target, connection!, cancellationToken).ConfigureAwait(false);
                using var listed = await PostAsync(client, "collections/list", target.Body(), cancellationToken).ConfigureAwait(false);
                result.Result = listed.RootElement.GetProperty("data").EnumerateArray().Select(item => item.GetString()!)
                    .Where(target.Allows).OrderBy(name => name, StringComparer.Ordinal)
                    .Select(name => new NativeDataSource(name, "collection", null)).ToList();
                result.Message = $"{result.Result.Count} collections.";
            }
            catch (Exception cause) when (IsFailure(cause, cancellationToken))
            {
                Failed(result, connection, cause, "Listing Milvus collections failed", "NATIVE_IMPORT_LIST_FAILED");
            }
            return result;
        }

        public static async Task<OASISResult<NativeRecordPage>> ReadAsync(string sourceName, string? continuationToken, int pageSize,
            NativeConnection? connection, CancellationToken cancellationToken)
        {
            var result = new OASISResult<NativeRecordPage>();
            try
            {
                if (pageSize < 1) throw new ArgumentException("Page size must be at least 1.");
                var target = Target.Require(connection);
                if (sourceName == null || !target.Allows(sourceName))
                    throw new ArgumentException($"'{sourceName}' is not an importable collection of this connection.");
                using var client = await ConnectAsync(target, connection!, cancellationToken).ConfigureAwait(false);
                var describe = target.Body();
                describe["collectionName"] = sourceName;
                using var described = await PostAsync(client, "collections/describe", describe, cancellationToken).ConfigureAwait(false);
                var fields = described.RootElement.GetProperty("data").GetProperty("fields").EnumerateArray().ToList();
                var primary = fields.Single(field => field.TryGetProperty("primaryKey", out var key) && key.GetBoolean());
                var key = primary.GetProperty("name").GetString()!;
                var textKey = primary.GetProperty("type").GetString()!.StartsWith("VarChar", StringComparison.OrdinalIgnoreCase);
                if (!Name.IsMatch(key)) throw new InvalidDataException("The primary key field name cannot be queried.");
                var vectors = new HashSet<string>(fields
                    .Where(field => field.GetProperty("type").GetString()!.Contains("Vector", StringComparison.OrdinalIgnoreCase))
                    .Select(field => field.GetProperty("name").GetString()!), StringComparer.Ordinal);

                var size = Math.Min(pageSize, MaximumNativePage);
                string filter;
                if (textKey)
                    filter = continuationToken == null ? $"{key} >= \"\""
                        : $"{key} > \"{continuationToken.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";
                else
                    filter = continuationToken == null ? $"{key} >= {long.MinValue + 1}"
                        : $"{key} > {long.Parse(continuationToken, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture)}";
                var query = target.Body();
                query["collectionName"] = sourceName;
                query["filter"] = filter;
                query["limit"] = size;
                query["outputFields"] = new[] { "*" };
                query["consistencyLevel"] = "Strong";
                // A limited query returns the lowest primary keys that match, so the largest returned key starts the next page.
                using var queried = await PostAsync(client, "entities/query", query, cancellationToken).ConfigureAwait(false);
                var records = new List<NativeRecord>();
                foreach (var entity in queried.RootElement.GetProperty("data").EnumerateArray())
                {
                    var values = new Dictionary<string, object>(StringComparer.Ordinal);
                    foreach (var property in entity.EnumerateObject())
                        if (!vectors.Contains(property.Name)) values[property.Name] = Value(property.Value);
                    var identity = entity.GetProperty(key);
                    records.Add(new NativeRecord(sourceName,
                        identity.ValueKind == JsonValueKind.String ? identity.GetString()! : identity.GetRawText(), values));
                }
                records = textKey
                    ? records.OrderBy(record => record.NativeKey, StringComparer.Ordinal).ToList()
                    : records.OrderBy(record => long.Parse(record.NativeKey, CultureInfo.InvariantCulture)).ToList();
                result.Result = new NativeRecordPage(records, records.Count == size ? records[^1].NativeKey : null!);
            }
            catch (Exception cause) when (IsFailure(cause, cancellationToken))
            {
                Failed(result, connection, cause, $"Reading Milvus collection '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        private static async Task<HttpClient> ConnectAsync(Target target, NativeConnection connection, CancellationToken cancellationToken)
        {
            await NativeConnectionGuard.EnsurePublicHostAsync(target.Endpoint.DnsSafeHost, cancellationToken).ConfigureAwait(false);
            var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = target.Endpoint, Timeout = NativeImportOptions.ReadTimeout, MaxResponseContentBufferSize = 16 * 1024 * 1024
            };
            var token = connection.Optional("token");
            if (token != null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        private static async Task<JsonDocument> PostAsync(HttpClient client, string path, Dictionary<string, object> body,
            CancellationToken cancellationToken)
        {
            using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var response = await client.PostAsync("v2/vectordb/" + path, content, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new InvalidDataException($"Milvus answered {(int)response.StatusCode}.");
            var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
            var code = document.RootElement.GetProperty("code").GetInt32();
            if (code == 0 || code == 200) return document;
            var message = document.RootElement.TryGetProperty("message", out var text) ? text.GetString() : null;
            document.Dispose();
            throw new InvalidDataException($"Milvus error {code}: {message}");
        }

        private static object Value(JsonElement value) => (value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
            JsonValueKind.Number when value.TryGetDecimal(out var exact) => exact,
            _ => (object)value.GetRawText()
        })!;

        private static bool IsFailure(Exception cause, CancellationToken cancellationToken) =>
            cause is InvalidOperationException or InvalidDataException or ArgumentException or HttpRequestException or JsonException
                or KeyNotFoundException or FormatException or OverflowException
            || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

        private static void Failed<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
        {
            var message = NativeConnectionGuard.Explain(cause);
            message = connection?.Redact(message, "token") ?? message;
            var refused = cause is NativeConnectionRefusedException;
            OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
            result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
        }

        private sealed record Target(Uri Endpoint, string? Database, string[] Collections)
        {
            /// <summary>OASIS's own "oasis_" collections are never read.</summary>
            public bool Allows(string name) => name != null && Name.IsMatch(name) && !name.StartsWith("oasis_", StringComparison.Ordinal)
                && (Collections.Length == 0 || Collections.Contains(name, StringComparer.Ordinal));

            public Dictionary<string, object> Body()
            {
                var body = new Dictionary<string, object>(StringComparer.Ordinal);
                if (Database != null) body["dbName"] = Database;
                return body;
            }

            public static Target Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("Milvus native import has no configured store: send a connection.")
                : Parse(connection);

            public static Target Parse(NativeConnection connection)
            {
                connection.RequireOnly(Settings);
                if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint)
                    || !(endpoint.Scheme == Uri.UriSchemeHttps || endpoint.Scheme == Uri.UriSchemeHttp && NativeConnectionGuard.AllowPrivate)
                    || !string.IsNullOrEmpty(endpoint.UserInfo) || endpoint.AbsolutePath != "/" || endpoint.Query.Length > 0)
                    throw new NativeConnectionRefusedException("endpoint must be the https origin of a Milvus or Zilliz Cloud cluster.");
                return new Target(endpoint, connection.Optional("database"),
                    (connection.Optional("collections") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }
    }
}
