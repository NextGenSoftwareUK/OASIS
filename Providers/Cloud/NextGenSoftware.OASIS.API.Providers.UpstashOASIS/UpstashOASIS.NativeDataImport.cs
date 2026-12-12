#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.UpstashOASIS
{
    /// <summary>
    /// Native data import over the Upstash Redis REST API with a caller-supplied database. Each key pattern is a source and
    /// each matching key a record, read with read commands only. OASIS's own keys are never read. There is no configured store.
    /// </summary>
    public partial class UpstashOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 100;
        private static readonly string[] NativeConnectionSettings = { "url", "token", "patterns" };
        private static readonly string[] NativeOasisPrefixes =
            { "oasis", "avatar:", "avatars:", "detail:", "details:", "holon:", "holons:" };

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.UpstashOASIS;

        public string DescribeNativeConnection(NativeConnection connection) => connection == null
            ? null! : "upstash://" + NativeTarget.Parse(connection).Server.Authority.ToLowerInvariant();

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                // A sign-in or network failure surfaces here; counting would scan the whole keyspace per pattern.
                using var ping = await CommandNativeAsync(client, cancellationToken, "PING").ConfigureAwait(false);
                result.Result = target.Patterns.Select(pattern => new NativeDataSource(pattern, "key pattern", null)).ToList();
                result.Message = $"{target.Patterns.Length} key patterns.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, "Listing Upstash key patterns failed", "NATIVE_IMPORT_LIST_FAILED");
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
                if (!target.Patterns.Contains(sourceName, StringComparer.Ordinal))
                    throw new ArgumentException($"'{sourceName}' is not one of the connection's key patterns.");
                var size = Math.Min(pageSize, MaximumNativePage);
                using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);

                // SCAN is unordered and may repeat keys, so each page scans the matching keys and keeps the next size + 1
                // in ordinal order after the last one returned; memory stays bounded by the page.
                var next = new SortedSet<string>(StringComparer.Ordinal);
                var cursor = "0";
                do
                {
                    using var scanned = await CommandNativeAsync(client, cancellationToken, "SCAN", cursor, "MATCH", sourceName, "COUNT", "500")
                        .ConfigureAwait(false);
                    var answer = scanned.RootElement.GetProperty("result");
                    cursor = Text(answer[0]);
                    foreach (var item in answer[1].EnumerateArray())
                    {
                        var key = Text(item);
                        if (IsOasisKey(key) || continuationToken != null && string.CompareOrdinal(key, continuationToken) <= 0) continue;
                        next.Add(key);
                        if (next.Count > size + 1) next.Remove(next.Max!);
                    }
                } while (cursor != "0");

                var records = new List<NativeRecord>();
                var page = next.Take(size).ToList();
                foreach (var key in page)
                {
                    var fields = await ReadNativeFieldsAsync(client, key, cancellationToken).ConfigureAwait(false);
                    if (fields != null) records.Add(new NativeRecord(sourceName, key, fields));
                }
                var more = next.Count > size;
                if (records.Count == 0 && more)
                    throw new InvalidOperationException("The keys on this page were removed while being read; run the import again.");
                result.Result = new NativeRecordPage(records, more ? page[^1] : null!);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, $"Reading Upstash keys '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        private static bool IsOasisKey(string key) => NativeOasisPrefixes.Any(prefix => key.StartsWith(prefix, StringComparison.Ordinal));

        private static string Text(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();

        /// <summary>Null when the key expired or was deleted after the scan.</summary>
        private static async Task<Dictionary<string, object>?> ReadNativeFieldsAsync(HttpClient client, string key, CancellationToken cancellationToken)
        {
            async Task<JsonElement> Run(params string[] command)
            {
                using var answer = await CommandNativeAsync(client, cancellationToken, command).ConfigureAwait(false);
                return answer.RootElement.GetProperty("result").Clone();
            }
            var fields = new Dictionary<string, object>(StringComparer.Ordinal);
            var type = Text(await Run("TYPE", key).ConfigureAwait(false));
            switch (type)
            {
                case "none":
                    return null;
                case "string":
                    var value = await Run("GET", key).ConfigureAwait(false);
                    if (value.ValueKind == JsonValueKind.Null) return null;
                    AddStringValue(fields, Text(value));
                    break;
                case "hash":
                    var pairs = (await Run("HGETALL", key).ConfigureAwait(false)).EnumerateArray().Select(Text).ToList();
                    for (var index = 0; index + 1 < pairs.Count; index += 2) fields[pairs[index]] = pairs[index + 1];
                    break;
                case "list":
                    fields["value"] = JsonSerializer.Serialize((await Run("LRANGE", key, "0", "-1").ConfigureAwait(false)).EnumerateArray().Select(Text));
                    break;
                case "set":
                    fields["value"] = JsonSerializer.Serialize((await Run("SMEMBERS", key).ConfigureAwait(false)).EnumerateArray().Select(Text)
                        .OrderBy(member => member, StringComparer.Ordinal));
                    break;
                case "zset":
                    var ranked = (await Run("ZRANGE", key, "0", "-1", "WITHSCORES").ConfigureAwait(false)).EnumerateArray().Select(Text).ToList();
                    fields["value"] = JsonSerializer.Serialize(Enumerable.Range(0, ranked.Count / 2)
                        .Select(index => new { member = ranked[index * 2], score = ranked[index * 2 + 1] }));
                    break;
                default:
                    throw new InvalidOperationException($"Key '{key}' has a type native import cannot read ({type}); narrow the pattern.");
            }
            return fields;
        }

        /// <summary>A JSON object stored as a string becomes its top-level fields; anything else is one "value" field.</summary>
        private static void AddStringValue(Dictionary<string, object> fields, string text)
        {
            if (text.TrimStart().StartsWith('{'))
            {
                try
                {
                    using var document = JsonDocument.Parse(text);
                    foreach (var property in document.RootElement.EnumerateObject())
                        fields[property.Name] = (property.Value.ValueKind switch
                        {
                            JsonValueKind.String => property.Value.GetString(),
                            JsonValueKind.True => true,
                            JsonValueKind.False => false,
                            JsonValueKind.Null => null,
                            JsonValueKind.Number when property.Value.TryGetInt64(out var whole) => whole,
                            JsonValueKind.Number when property.Value.TryGetDecimal(out var exact) => exact,
                            _ => (object)property.Value.GetRawText()
                        })!;
                    return;
                }
                catch (JsonException) { fields.Clear(); }
            }
            fields["value"] = text;
        }

        private static async Task<HttpClient> ConnectNativeAsync(NativeTarget target, NativeConnection connection, CancellationToken cancellationToken)
        {
            var token = connection.Require("token");
            await NativeConnectionGuard.EnsurePublicHostAsync(target.Server.DnsSafeHost, cancellationToken).ConfigureAwait(false);
            var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = target.Server, Timeout = NativeImportOptions.ReadTimeout, MaxResponseContentBufferSize = 16 * 1024 * 1024
            };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        private static async Task<JsonDocument> CommandNativeAsync(HttpClient client, CancellationToken cancellationToken, params string[] command)
        {
            using var content = new StringContent(JsonSerializer.Serialize(command), Encoding.UTF8);
            // Exactly application/json: REST front ends reject a charset parameter.
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var response = await client.PostAsync("", content, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new InvalidDataException($"Upstash answered {(int)response.StatusCode}.");
            return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
        }

        private static bool IsNativeFailure(Exception cause, CancellationToken cancellationToken) =>
            cause is InvalidOperationException or InvalidDataException or ArgumentException or HttpRequestException or JsonException
                or KeyNotFoundException || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

        private static void NativeFailure<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
        {
            var message = NativeConnectionGuard.Explain(cause);
            message = connection?.Redact(message, "token") ?? message;
            var refused = cause is NativeConnectionRefusedException;
            OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
            result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
        }

        private sealed record NativeTarget(Uri Server, string[] Patterns)
        {
            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("Upstash native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server)
                    || !(server.Scheme == Uri.UriSchemeHttps || server.Scheme == Uri.UriSchemeHttp && NativeConnectionGuard.AllowPrivate)
                    || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                    throw new NativeConnectionRefusedException("url must be the https REST origin of an Upstash database.");
                var patterns = connection.Require("patterns").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct(StringComparer.Ordinal).ToArray();
                if (patterns.Length == 0)
                    throw new NativeConnectionRefusedException("'patterns' needs at least one key pattern, for example 'user:*'.");
                if (patterns.Any(IsOasisKey)) throw new NativeConnectionRefusedException("OASIS's own keys cannot be imported.");
                return new NativeTarget(server, patterns);
            }
        }
    }
}
