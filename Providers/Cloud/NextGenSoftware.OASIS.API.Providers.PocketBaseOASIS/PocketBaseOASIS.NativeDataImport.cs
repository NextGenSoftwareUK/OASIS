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

namespace NextGenSoftware.OASIS.API.Providers.PocketBaseOASIS
{
    /// <summary>
    /// Native data import: reads another application's PocketBase over its REST API. Each collection is a source and each
    /// record is identified by its id. Apart from signing in, only GET requests are sent. There is no configured store.
    /// </summary>
    public partial class PocketBaseOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private const int MaximumNativeResponseBytes = 16 * 1024 * 1024;
        private static readonly string[] NativeConnectionSettings = { "url", "email", "password", "collections" };
        private static readonly Regex NativeName = new Regex("^[A-Za-z0-9_]{1,255}$", RegexOptions.CultureInvariant);

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.PocketBaseOASIS;

        public string DescribeNativeConnection(NativeConnection connection) =>
            connection == null ? null! : "pocketbase://" + NativeTarget.Parse(connection).Server.Authority.ToLowerInvariant();

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                using var session = await NativeSession.OpenAsync(target, connection, cancellationToken).ConfigureAwait(false);
                using var listed = await session.GetAsync("api/collections?perPage=500&sort=name", cancellationToken).ConfigureAwait(false);
                result.Result = listed.RootElement.GetProperty("items").EnumerateArray()
                    .Where(item => !(item.TryGetProperty("system", out var system) && system.GetBoolean()))
                    .Select(item => item.GetProperty("name").GetString()!).Where(target.Allows)
                    .Select(name => new NativeDataSource(name, "collection", null)).ToList();
                result.Message = $"{result.Result.Count} PocketBase collections.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, "Listing PocketBase collections failed", "NATIVE_IMPORT_LIST_FAILED");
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
                var limit = Math.Min(pageSize, MaximumNativePage - 1);
                var path = $"api/collections/{sourceName}/records?sort=id&skipTotal=1&perPage={limit + 1}";
                if (continuationToken != null)
                {
                    if (!NativeName.IsMatch(continuationToken)) throw new ArgumentException("The continuation token does not belong to this collection.");
                    path += "&filter=" + Uri.EscapeDataString($"id>'{continuationToken}'");
                }
                using var session = await NativeSession.OpenAsync(target, connection, cancellationToken).ConfigureAwait(false);
                using var answer = await session.GetAsync(path, cancellationToken).ConfigureAwait(false);
                var items = answer.RootElement.GetProperty("items").EnumerateArray().ToList();
                var records = items.Take(limit).Select(item => new NativeRecord(sourceName, item.GetProperty("id").GetString()!,
                    item.EnumerateObject().Where(field => field.Name is not ("collectionId" or "collectionName"))
                        .ToDictionary(field => field.Name, field => NativeValue(field.Value), StringComparer.Ordinal))).ToList();
                result.Result = new NativeRecordPage(records, items.Count > limit ? records[^1].NativeKey : null!);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, $"Reading PocketBase collection '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        private sealed class NativeSession : IDisposable
        {
            private readonly HttpClient _client;
            private NativeSession(HttpClient client) => _client = client;

            public static async Task<NativeSession> OpenAsync(NativeTarget target, NativeConnection connection,
                CancellationToken cancellationToken)
            {
                var email = connection.Require("email");
                var password = connection.Require("password");
                await NativeConnectionGuard.EnsurePublicHostAsync(target.Server.DnsSafeHost, cancellationToken).ConfigureAwait(false);
                var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
                {
                    BaseAddress = target.Server,
                    Timeout = NativeImportOptions.ReadTimeout,
                    MaxResponseContentBufferSize = MaximumNativeResponseBytes
                };
                try
                {
                    using var response = await client.PostAsync("api/collections/_superusers/auth-with-password",
                        new StringContent(JsonSerializer.Serialize(new Dictionary<string, string> { ["identity"] = email, ["password"] = password }),
                            Encoding.UTF8, "application/json"), cancellationToken).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                        throw new InvalidDataException($"PocketBase refused the superuser sign-in ({(int)response.StatusCode}).");
                    using var signedIn = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(signedIn.RootElement.GetProperty("token").GetString()!);
                    return new NativeSession(client);
                }
                catch
                {
                    client.Dispose();
                    throw;
                }
            }

            public async Task<JsonDocument> GetAsync(string path, CancellationToken cancellationToken)
            {
                using var response = await _client.GetAsync(path, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) throw new InvalidDataException($"PocketBase answered {(int)response.StatusCode}.");
                return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
            }

            public void Dispose() => _client.Dispose();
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

        private sealed record NativeTarget(Uri Server, string[] Collections)
        {
            /// <summary>OASIS's own oasis_ collections and system collections are never read.</summary>
            public bool Allows(string name) => NativeName.IsMatch(name) && !name.StartsWith('_')
                && !name.StartsWith("oasis_", StringComparison.OrdinalIgnoreCase)
                && (Collections.Length == 0 || Collections.Contains(name, StringComparer.Ordinal));

            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("PocketBase native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server)
                    || !(server.Scheme == Uri.UriSchemeHttps || server.Scheme == Uri.UriSchemeHttp && NativeConnectionGuard.AllowPrivate)
                    || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                    throw new NativeConnectionRefusedException("url must be the https origin of a PocketBase server.");
                return new NativeTarget(server,
                    (connection.Optional("collections") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }
    }
}
