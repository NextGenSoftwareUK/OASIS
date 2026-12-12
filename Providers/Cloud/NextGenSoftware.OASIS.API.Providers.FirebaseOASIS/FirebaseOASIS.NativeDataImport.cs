#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.FirebaseOASIS
{
    /// <summary>
    /// Native data import: reads another application's Firebase Realtime Database over its REST API with GET requests only.
    /// Each node is a source and each child a record keyed by its key. There is no configured demo store.
    /// </summary>
    public partial class FirebaseOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private const int MaximumNativeResponseBytes = 16 * 1024 * 1024;
        private static readonly string[] NativeConnectionSettings = { "url", "accessToken", "authToken", "nodes", "namespace" };
        private static readonly char[] ForbiddenKeyCharacters = { '.', '#', '$', '[', ']' };

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.FirebaseOASIS;

        public string DescribeNativeConnection(NativeConnection connection)
        {
            if (connection == null) return null!;
            var target = NativeTarget.Parse(connection);
            return "firebase://" + target.Server.Authority.ToLowerInvariant() + (target.Namespace == null ? "" : "/" + target.Namespace);
        }

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                IEnumerable<string> names = target.Nodes;
                if (target.Nodes.Length == 0)
                {
                    using var root = await GetNativeAsync(target, connection, "", "shallow=true", cancellationToken).ConfigureAwait(false);
                    names = root.RootElement.ValueKind == JsonValueKind.Object
                        ? root.RootElement.EnumerateObject().Select(property => property.Name).ToList()
                        : Enumerable.Empty<string>();
                }
                result.Result = names.Where(target.Allows).OrderBy(name => name, StringComparer.Ordinal)
                    .Select(name => new NativeDataSource(name, "node", null)).ToList();
                result.Message = $"{result.Result.Count} Firebase nodes.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, "Listing Firebase nodes failed", "NATIVE_IMPORT_LIST_FAILED");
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
                    throw new ArgumentException($"'{sourceName}' is not an importable node of this connection.");
                var limit = Math.Min(pageSize, MaximumNativePage);
                // One extra child is requested: its key is where the next page starts.
                var query = "orderBy=%22%24key%22&limitToFirst=" + (limit + 1);
                if (continuationToken != null) query += "&startAt=" + Uri.EscapeDataString(JsonSerializer.Serialize(continuationToken));
                var path = string.Join("/", sourceName.Split('/').Select(Uri.EscapeDataString));
                using var answer = await GetNativeAsync(target, connection, path, query, cancellationToken).ConfigureAwait(false);
                var children = Children(answer.RootElement).OrderBy(child => child.Key, FirebaseKeyOrder.Instance).ToList();
                var records = children.Take(limit).Select(child => new NativeRecord(sourceName, child.Key, Fields(child.Value))).ToList();
                result.Result = new NativeRecordPage(records, children.Count > limit ? children[limit].Key : null!);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, $"Reading Firebase node '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        /// <summary>Firebase answers with an array when the keys are small integers; its positions are then the keys.</summary>
        private static IEnumerable<(string Key, JsonElement Value)> Children(JsonElement node) => node.ValueKind switch
        {
            JsonValueKind.Object => node.EnumerateObject().Select(property => (property.Name, property.Value)),
            JsonValueKind.Array => node.EnumerateArray()
                .Select((value, index) => (index.ToString(CultureInfo.InvariantCulture), value))
                .Where(child => child.value.ValueKind != JsonValueKind.Null),
            JsonValueKind.Null => Enumerable.Empty<(string, JsonElement)>(),
            _ => throw new InvalidDataException("The node holds a single value, not children to import.")
        };

        private static Dictionary<string, object> Fields(JsonElement value) => value.ValueKind == JsonValueKind.Object
            ? value.EnumerateObject().ToDictionary(field => field.Name, field => NativeValue(field.Value), StringComparer.Ordinal)
            : new Dictionary<string, object>(StringComparer.Ordinal) { ["value"] = NativeValue(value) };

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

        /// <summary>The order Firebase pages $key in: 32-bit integer keys first, by number, then the rest by text.</summary>
        private sealed class FirebaseKeyOrder : IComparer<string>
        {
            public static readonly FirebaseKeyOrder Instance = new FirebaseKeyOrder();
            public int Compare(string? left, string? right)
            {
                var leftIsNumber = int.TryParse(left, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var a);
                var rightIsNumber = int.TryParse(right, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var b);
                if (leftIsNumber && rightIsNumber) return a.CompareTo(b);
                if (leftIsNumber != rightIsNumber) return leftIsNumber ? -1 : 1;
                return string.CompareOrdinal(left, right);
            }
        }

        private static async Task<JsonDocument> GetNativeAsync(NativeTarget target, NativeConnection connection, string path, string query,
            CancellationToken cancellationToken)
        {
            await NativeConnectionGuard.EnsurePublicHostAsync(target.Server.DnsSafeHost, cancellationToken).ConfigureAwait(false);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                Timeout = NativeImportOptions.ReadTimeout,
                MaxResponseContentBufferSize = MaximumNativeResponseBytes
            };
            var secret = connection.Optional("authToken");
            if (target.Namespace != null) query += "&ns=" + Uri.EscapeDataString(target.Namespace);
            if (secret != null) query += "&auth=" + Uri.EscapeDataString(secret);
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(target.Server, path + ".json?" + query));
            var bearer = connection.Optional("accessToken");
            if (bearer != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new InvalidDataException($"Firebase answered {(int)response.StatusCode}.");
            return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
        }

        private static bool IsNativeFailure(Exception cause, CancellationToken cancellationToken) =>
            cause is InvalidOperationException or InvalidDataException or ArgumentException or HttpRequestException or JsonException
                || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

        private static void NativeFailure<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
        {
            var message = NativeConnectionGuard.Explain(cause);
            message = connection?.Redact(message, "authToken", "accessToken") ?? message;
            var refused = cause is NativeConnectionRefusedException;
            // The exception is not attached: a request address can carry the auth parameter.
            OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
            result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
        }

        private sealed record NativeTarget(Uri Server, string? Namespace, string[] Nodes)
        {
            /// <summary>OASIS's own oasis_ nodes are never read.</summary>
            public bool Allows(string name) => !string.IsNullOrEmpty(name)
                && name.Split('/').All(segment => segment.Length > 0 && segment.IndexOfAny(ForbiddenKeyCharacters) < 0
                    && !segment.StartsWith("oasis_", StringComparison.OrdinalIgnoreCase))
                && (Nodes.Length == 0 || Nodes.Contains(name, StringComparer.Ordinal));

            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("Firebase native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server)
                    || !(server.Scheme == Uri.UriSchemeHttps || server.Scheme == Uri.UriSchemeHttp && NativeConnectionGuard.AllowPrivate)
                    || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                    throw new NativeConnectionRefusedException("url must be the https origin of a Realtime Database; send tokens as separate settings.");
                var space = connection.Optional("namespace");
                if (space != null && !NativeConnectionGuard.AllowPrivate)
                    throw new NativeConnectionRefusedException("'namespace' is only for a local emulator.");
                return new NativeTarget(server, space,
                    (connection.Optional("nodes") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }
    }
}
