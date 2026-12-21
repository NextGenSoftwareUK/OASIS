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

namespace NextGenSoftware.OASIS.API.Providers.ArcadeDBOASIS
{
    /// <summary>
    /// Native data import from another application's ArcadeDB database with a caller-supplied connection. Each document,
    /// vertex or edge type is a source and each of its records (not its subtypes') a record keyed by its RID, paged in RID
    /// order. Only the read-only query endpoint is used. The OASIS database is never read. There is no configured store.
    /// </summary>
    public partial class ArcadeDBOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private static readonly string[] NativeConnectionSettings = { "url", "username", "password", "database", "types" };
        private static readonly Regex NativeName = new Regex("^[A-Za-z_][A-Za-z0-9_-]{0,127}$", RegexOptions.CultureInvariant);
        private static readonly Regex NativeRid = new Regex("^#[0-9]{1,9}:[0-9]{1,18}$", RegexOptions.CultureInvariant);

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.ArcadeDBOASIS;

        public string DescribeNativeConnection(NativeConnection connection)
        {
            if (connection == null) return null!;
            var target = NativeTarget.Parse(connection);
            return "arcadedb://" + target.Server.Authority.ToLowerInvariant() + "/" + target.Database;
        }

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                using var answer = await QueryNativeAsync(target, connection, "SELECT name, type FROM schema:types", cancellationToken)
                    .ConfigureAwait(false);
                result.Result = answer.RootElement.GetProperty("result").EnumerateArray()
                    .Select(row => (Name: row.GetProperty("name").GetString()!, Kind: row.GetProperty("type").GetString()!))
                    .Where(type => target.Allows(type.Name)).OrderBy(type => type.Name, StringComparer.Ordinal)
                    .Select(type => new NativeDataSource(type.Name, type.Kind + " type", null)).ToList();
                result.Message = $"{result.Result.Count} types.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, "Listing ArcadeDB types failed", "NATIVE_IMPORT_LIST_FAILED");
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
                    throw new ArgumentException($"'{sourceName}' is not an importable type of this connection.");
                if (continuationToken != null && !NativeRid.IsMatch(continuationToken))
                    throw new ArgumentException("The continuation token is not a record identifier.");
                var limit = Math.Min(pageSize, MaximumNativePage);
                // One extra row says whether there is another page. Names and identifiers are validated before use.
                var sql = $"SELECT FROM `{sourceName}` WHERE @type = '{sourceName}'" +
                    (continuationToken == null ? "" : $" AND @rid > {continuationToken}") + $" ORDER BY @rid LIMIT {limit + 1}";
                using var answer = await QueryNativeAsync(target, connection, sql, cancellationToken).ConfigureAwait(false);
                var rows = answer.RootElement.GetProperty("result").EnumerateArray().ToList();
                var records = rows.Take(limit).Select(row => new NativeRecord(sourceName, row.GetProperty("@rid").GetString()!,
                    row.EnumerateObject().Where(field => !field.Name.StartsWith("@", StringComparison.Ordinal))
                        .ToDictionary(field => field.Name, field => NativeValue(field.Value), StringComparer.Ordinal))).ToList();
                result.Result = new NativeRecordPage(records, rows.Count > limit ? records[^1].NativeKey : null!);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, $"Reading ArcadeDB type '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        private static async Task<JsonDocument> QueryNativeAsync(NativeTarget target, NativeConnection connection, string sql,
            CancellationToken cancellationToken, IReadOnlyDictionary<string, object>? parameters = null)
        {
            var username = connection.Require("username");
            var password = connection.Require("password");
            await NativeConnectionGuard.EnsurePublicHostAsync(target.Server.DnsSafeHost, cancellationToken).ConfigureAwait(false);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = target.Server, Timeout = NativeImportOptions.ReadTimeout, MaxResponseContentBufferSize = 16 * 1024 * 1024
            };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes(username + ":" + password)));
            using var content = new StringContent(JsonSerializer.Serialize(new { language = "sql", command = sql, @params = parameters ?? new Dictionary<string, object>() }), Encoding.UTF8,
                "application/json");
            using var response = await client.PostAsync("api/v1/query/" + target.Database, content, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new InvalidDataException($"ArcadeDB answered {(int)response.StatusCode}.");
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

        private sealed record NativeTarget(Uri Server, string Database, string[] Types)
        {
            public bool Allows(string name) => name != null && NativeName.IsMatch(name)
                && (Types.Length == 0 || Types.Contains(name, StringComparer.Ordinal));

            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("ArcadeDB native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server)
                    || !(server.Scheme == Uri.UriSchemeHttps || server.Scheme == Uri.UriSchemeHttp && NativeConnectionGuard.AllowPrivate)
                    || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                    throw new NativeConnectionRefusedException("url must be the https origin of an ArcadeDB server.");
                var database = connection.Require("database");
                if (!NativeName.IsMatch(database) || database.Equals("oasis", StringComparison.OrdinalIgnoreCase))
                    throw new NativeConnectionRefusedException("database must name another application's database.");
                return new NativeTarget(server, database,
                    (connection.Optional("types") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }
    }
}
