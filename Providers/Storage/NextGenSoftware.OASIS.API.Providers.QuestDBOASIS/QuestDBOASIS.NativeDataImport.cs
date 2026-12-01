#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.QuestDBOASIS
{
    /// <summary>
    /// Native data import from a caller's QuestDB over its REST API. Each table is a source and each row a record, paged by
    /// row position (QuestDB appends in designated-timestamp order). A row is identified by the table's deduplication keys,
    /// or by a hash of its values when it declares none. OASIS's own "oasis_" tables are never read. There is no configured
    /// store.
    /// </summary>
    public partial class QuestDBOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private static readonly string[] NativeConnectionSettings = { "url", "username", "password", "tables" };
        private static readonly Regex NativeName = new Regex("^[A-Za-z_][A-Za-z0-9_]{0,126}$", RegexOptions.CultureInvariant);

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.QuestDBOASIS;

        public string DescribeNativeConnection(NativeConnection connection) => connection == null
            ? null! : "questdb://" + NativeTarget.Parse(connection).Server.Authority.ToLowerInvariant();

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                using var answer = await QueryNativeAsync(client, "SELECT table_name FROM tables()", cancellationToken).ConfigureAwait(false);
                result.Result = answer.RootElement.GetProperty("dataset").EnumerateArray().Select(row => row[0].GetString()!)
                    .Where(target.Allows).OrderBy(name => name, StringComparer.Ordinal)
                    .Select(name => new NativeDataSource(name, "table", null)).ToList();
                result.Message = $"{result.Result.Count} tables.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, "Listing QuestDB tables failed", "NATIVE_IMPORT_LIST_FAILED");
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
                    throw new ArgumentException($"'{sourceName}' is not an importable table of this connection.");
                long offset = 0;
                if (continuationToken != null && !long.TryParse(continuationToken, NumberStyles.None, CultureInfo.InvariantCulture, out offset))
                    throw new ArgumentException("The continuation token is not valid.");
                var limit = Math.Min(pageSize, MaximumNativePage);
                using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);

                // The table name was validated above, so it is safe inside the statement.
                using var described = await QueryNativeAsync(client,
                    $"SELECT \"column\", upsertKey FROM table_columns('{sourceName}')", cancellationToken).ConfigureAwait(false);
                var keys = described.RootElement.GetProperty("dataset").EnumerateArray()
                    .Where(row => row[1].ValueKind == JsonValueKind.True).Select(row => row[0].GetString()!).ToArray();

                // One extra row says whether there is another page.
                using var answer = await QueryNativeAsync(client,
                    $"SELECT * FROM '{sourceName}' LIMIT {offset}, {offset + limit + 1}", cancellationToken).ConfigureAwait(false);
                var columns = answer.RootElement.GetProperty("columns").EnumerateArray()
                    .Select(column => (Name: column.GetProperty("name").GetString()!, Type: column.GetProperty("type").GetString()!.ToUpperInvariant()))
                    .ToList();
                var rows = answer.RootElement.GetProperty("dataset").EnumerateArray().ToList();
                var records = rows.Take(limit).Select(row =>
                {
                    var fields = new Dictionary<string, object>(StringComparer.Ordinal);
                    for (var index = 0; index < columns.Count; index++) fields[columns[index].Name] = NativeCell(row[index], columns[index].Type);
                    return new NativeRecord(sourceName, Identity(fields, keys), fields);
                }).ToList();
                result.Result = new NativeRecordPage(records,
                    rows.Count > limit ? (offset + limit).ToString(CultureInfo.InvariantCulture) : null!);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, $"Reading QuestDB table '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        private static string Identity(Dictionary<string, object> fields, string[] keys)
        {
            var parts = (keys.Length > 0 ? keys : fields.Keys.OrderBy(key => key, StringComparer.Ordinal).ToArray())
                .Select(key => new[] { key, fields[key] switch
                {
                    null => null,
                    DateTime time => time.ToString("O", CultureInfo.InvariantCulture),
                    IFormattable value => value.ToString(null, CultureInfo.InvariantCulture),
                    var value => value.ToString()
                } }).ToArray();
            var text = JsonSerializer.Serialize(parts);
            return keys.Length > 0 ? text : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        }

        private static object NativeCell(JsonElement value, string type) => (value.ValueKind switch
        {
            JsonValueKind.Null => null,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String when type is "TIMESTAMP" or "DATE" && DateTime.TryParse(value.GetString(), CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var time) => time,
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number when type is "BYTE" or "SHORT" or "INT" or "LONG" && value.TryGetInt64(out var integer) => integer,
            JsonValueKind.Number when type is "FLOAT" or "DOUBLE" => value.GetDouble(),
            JsonValueKind.Number when value.TryGetDecimal(out var exact) => exact,
            _ => (object)value.GetRawText()
        })!;

        private static async Task<HttpClient> ConnectNativeAsync(NativeTarget target, NativeConnection connection,
            CancellationToken cancellationToken)
        {
            await NativeConnectionGuard.EnsurePublicHostAsync(target.Server.DnsSafeHost, cancellationToken).ConfigureAwait(false);
            var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = target.Server, Timeout = NativeImportOptions.ReadTimeout, MaxResponseContentBufferSize = 32 * 1024 * 1024
            };
            var username = connection.Optional("username");
            if (username != null)
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
                    Convert.ToBase64String(Encoding.UTF8.GetBytes(username + ":" + connection.Require("password"))));
            return client;
        }

        private static async Task<JsonDocument> QueryNativeAsync(HttpClient client, string sql, CancellationToken cancellationToken)
        {
            using var response = await client.GetAsync("exec?query=" + Uri.EscapeDataString(sql), cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new InvalidDataException($"QuestDB answered {(int)response.StatusCode}.");
            return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
        }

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

        private sealed record NativeTarget(Uri Server, string[] Tables)
        {
            public bool Allows(string name) => !string.IsNullOrEmpty(name) && NativeName.IsMatch(name)
                && !name.StartsWith("oasis_", StringComparison.OrdinalIgnoreCase)
                && (Tables.Length == 0 || Tables.Contains(name, StringComparer.Ordinal));

            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("QuestDB native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server)
                    || !(server.Scheme == Uri.UriSchemeHttps || server.Scheme == Uri.UriSchemeHttp && NativeConnectionGuard.AllowPrivate)
                    || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                    throw new NativeConnectionRefusedException("url must be the https origin of a QuestDB server.");
                return new NativeTarget(server,
                    (connection.Optional("tables") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }
    }
}
