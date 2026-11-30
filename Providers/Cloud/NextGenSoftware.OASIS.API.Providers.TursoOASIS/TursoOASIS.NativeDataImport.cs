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
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.TursoOASIS
{
    /// <summary>
    /// Native data import: reads another application's Turso (libSQL) database over its HTTP protocol with SELECT
    /// statements only. Each table with a primary key is a source and each row a record. There is no configured store.
    /// </summary>
    public partial class TursoOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private const int MaximumNativeResponseBytes = 16 * 1024 * 1024;
        private static readonly string[] NativeConnectionSettings = { "url", "authToken", "tables" };

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.TursoOASIS;

        public string DescribeNativeConnection(NativeConnection connection) =>
            connection == null ? null! : "turso://" + NativeTarget.Parse(connection).Server.Authority.ToLowerInvariant();

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                var sources = new List<NativeDataSource>();
                var unkeyed = 0;
                foreach (var name in await NativeTableNamesAsync(target, connection, cancellationToken).ConfigureAwait(false))
                {
                    if ((await NativeKeyColumnsAsync(target, connection, name, cancellationToken).ConfigureAwait(false)).Count == 0) unkeyed++;
                    else sources.Add(new NativeDataSource(name, "table", null));
                }
                result.Result = sources;
                result.Message = $"{sources.Count} Turso tables." +
                    (unkeyed == 0 ? "" : $" {unkeyed} without a primary key are not offered: their rows have no stable identity.");
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, "Listing Turso tables failed", "NATIVE_IMPORT_LIST_FAILED");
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
                if (!(await NativeTableNamesAsync(target, connection, cancellationToken).ConfigureAwait(false)).Contains(sourceName))
                    throw new ArgumentException($"'{sourceName}' is not an importable table of this database.");
                var keys = await NativeKeyColumnsAsync(target, connection, sourceName, cancellationToken).ConfigureAwait(false);
                if (keys.Count == 0) throw new ArgumentException($"'{sourceName}' has no primary key, so its rows have no stable identity.");
                var limit = Math.Min(pageSize, MaximumNativePage);

                var arguments = new List<NativeCell>();
                var after = "";
                if (continuationToken != null)
                {
                    // The token holds the last key with each value's SQLite type, so it is compared as it was stored.
                    var last = JsonSerializer.Deserialize<NativeCell[]>(continuationToken);
                    if (last == null || last.Length != keys.Count || last.Any(cell => cell == null || cell.type == null))
                        throw new ArgumentException("The continuation token does not belong to this table.");
                    after = $" WHERE ({string.Join(", ", keys.Select(Quote))}) > ({string.Join(", ", keys.Select(_ => "?"))})";
                    arguments.AddRange(last);
                }
                var sql = $"SELECT * FROM {Quote(sourceName)}{after} ORDER BY {string.Join(", ", keys.Select(Quote))} LIMIT {limit + 1}";
                var (columns, rows) = await QueryNativeAsync(target, connection, sql, arguments, cancellationToken).ConfigureAwait(false);

                var records = new List<NativeRecord>();
                NativeCell[]? lastKey = null;
                foreach (var row in rows.Take(limit))
                {
                    var fields = new Dictionary<string, object>(StringComparer.Ordinal);
                    for (var index = 0; index < columns.Count; index++) fields[columns[index]] = NativeValue(row[index]);
                    lastKey = keys.Select(key => row[columns.IndexOf(key)]).ToArray();
                    records.Add(new NativeRecord(sourceName,
                        JsonSerializer.Serialize(lastKey.Select(cell => cell.value ?? cell.base64).ToArray()), fields));
                }
                result.Result = new NativeRecordPage(records, rows.Count > limit ? JsonSerializer.Serialize(lastKey) : null!);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, $"Reading Turso table '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        /// <summary>One libSQL value: integers travel as text so large ones keep every digit.</summary>
        internal sealed class NativeCell
        {
            public string type { get; set; } = null!;
            [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
            public string? value { get; set; }
            [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
            public string? base64 { get; set; }
            [System.Text.Json.Serialization.JsonIgnore]
            public double? number { get; set; }
        }

        private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";

        private static object NativeValue(NativeCell cell) => cell.type switch
        {
            "null" => null!,
            "integer" => long.Parse(cell.value!, CultureInfo.InvariantCulture),
            "float" => cell.number!.Value,
            "blob" => cell.base64!,
            _ => cell.value!
        };

        private static async Task<List<string>> NativeTableNamesAsync(NativeTarget target, NativeConnection connection,
            CancellationToken cancellationToken)
        {
            var (_, rows) = await QueryNativeAsync(target, connection, "SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name",
                new List<NativeCell>(), cancellationToken).ConfigureAwait(false);
            return rows.Select(row => row[0].value!).Where(target.Allows).ToList();
        }

        private static async Task<List<string>> NativeKeyColumnsAsync(NativeTarget target, NativeConnection connection, string table,
            CancellationToken cancellationToken)
        {
            var (columns, rows) = await QueryNativeAsync(target, connection, $"SELECT name, pk FROM pragma_table_info(?) ORDER BY pk",
                new List<NativeCell> { new NativeCell { type = "text", value = table } }, cancellationToken).ConfigureAwait(false);
            return rows.Where(row => long.Parse(row[1].value!, CultureInfo.InvariantCulture) > 0).Select(row => row[0].value!).ToList();
        }

        private static async Task<(List<string> Columns, List<NativeCell[]> Rows)> QueryNativeAsync(NativeTarget target,
            NativeConnection connection, string sql, List<NativeCell> arguments, CancellationToken cancellationToken)
        {
            await NativeConnectionGuard.EnsurePublicHostAsync(target.Server.DnsSafeHost, cancellationToken).ConfigureAwait(false);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                Timeout = NativeImportOptions.ReadTimeout,
                MaxResponseContentBufferSize = MaximumNativeResponseBytes
            };
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(target.Server, "v2/pipeline"));
            var token = connection.Optional("authToken");
            if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var args = arguments.Select(cell => cell.type == "float"
                ? (object)new Dictionary<string, object> { ["type"] = "float", ["value"] = double.Parse(cell.value!, CultureInfo.InvariantCulture) }
                : cell);
            request.Content = new StringContent(JsonSerializer.Serialize(new
            {
                requests = new object[] { new { type = "execute", stmt = new { sql, args = args.ToArray(), want_rows = true } }, new { type = "close" } }
            }), Encoding.UTF8, "application/json");
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new InvalidDataException($"Turso answered {(int)response.StatusCode}.");
            using var answer = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
            var first = answer.RootElement.GetProperty("results")[0];
            if (first.GetProperty("type").GetString() != "ok")
                throw new InvalidDataException("Turso refused the query: " + first.GetProperty("error").GetProperty("message").GetString());
            var result = first.GetProperty("response").GetProperty("result");
            var columns = result.GetProperty("cols").EnumerateArray().Select(column => column.GetProperty("name").GetString()!).ToList();
            var rows = result.GetProperty("rows").EnumerateArray().Select(row => row.EnumerateArray().Select(Cell).ToArray()).ToList();
            return (columns, rows);
        }

        private static NativeCell Cell(JsonElement cell)
        {
            var type = cell.GetProperty("type").GetString()!;
            if (type == "float")
            {
                var number = cell.GetProperty("value").GetDouble();
                return new NativeCell { type = type, number = number, value = number.ToString("R", CultureInfo.InvariantCulture) };
            }
            return new NativeCell
            {
                type = type,
                value = cell.TryGetProperty("value", out var value) ? value.GetString() : null,
                base64 = cell.TryGetProperty("base64", out var bytes) ? bytes.GetString() : null
            };
        }

        private static bool IsNativeFailure(Exception cause, CancellationToken cancellationToken) =>
            cause is InvalidOperationException or InvalidDataException or ArgumentException or HttpRequestException or JsonException
                or KeyNotFoundException or FormatException || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

        private static void NativeFailure<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
        {
            var message = NativeConnectionGuard.Explain(cause);
            message = connection?.Redact(message, "authToken") ?? message;
            var refused = cause is NativeConnectionRefusedException;
            OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
            result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
        }

        private sealed record NativeTarget(Uri Server, string[] Tables)
        {
            /// <summary>OASIS's own, SQLite's and libSQL's tables are never read.</summary>
            public bool Allows(string name) => !string.IsNullOrEmpty(name)
                && !name.StartsWith("oasis_", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("sqlite_", StringComparison.OrdinalIgnoreCase)
                && !name.StartsWith("libsql_", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("_litestream", StringComparison.OrdinalIgnoreCase)
                && (Tables.Length == 0 || Tables.Contains(name, StringComparer.Ordinal));

            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("Turso native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                var url = connection.Require("url");
                // Turso shows database addresses as libsql://; the HTTP protocol is the same host over https.
                if (url.StartsWith("libsql://", StringComparison.OrdinalIgnoreCase)) url = "https://" + url.Substring("libsql://".Length);
                if (!Uri.TryCreate(url, UriKind.Absolute, out var server)
                    || !(server.Scheme == Uri.UriSchemeHttps || server.Scheme == Uri.UriSchemeHttp && NativeConnectionGuard.AllowPrivate)
                    || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                    throw new NativeConnectionRefusedException("url must be a database address (libsql:// or https://); send the token as authToken.");
                return new NativeTarget(server,
                    (connection.Optional("tables") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }
    }
}
