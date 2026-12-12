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
using Google.Apis.Auth.OAuth2;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.BigQueryOASIS
{
    /// <summary>
    /// Native data import from a caller's BigQuery dataset with the caller's own credentials (never the server's). Each table
    /// is a source and each row a record, listed through the free table-data API (no query job is run). BigQuery has no
    /// primary keys: a row is identified by the connection's <c>keyColumns</c>, or by a hash of its values, so identical rows
    /// are one record. There is no configured store.
    /// </summary>
    public partial class BigQueryOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private const string NativeTokenUri = "https://oauth2.googleapis.com/token";
        private const string NativeReadScope = "https://www.googleapis.com/auth/bigquery.readonly";
        private static readonly string[] NativeConnectionSettings =
            { "serviceAccountJson", "accessToken", "projectId", "dataset", "tables", "keyColumns", "endpoint" };
        private static readonly Regex NativeName = new Regex("^[A-Za-z0-9_-]{1,1024}$", RegexOptions.CultureInvariant);

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.BigQueryOASIS;

        public string DescribeNativeConnection(NativeConnection connection)
        {
            if (connection == null) return null!;
            var target = NativeTarget.Parse(connection);
            return $"bigquery://{target.Project}/{target.Dataset}";
        }

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                var names = new List<string>();
                string? page = null;
                do
                {
                    using var listed = await GetNativeJsonAsync(client, target.Tables_Path + "?maxResults=1000" +
                        (page == null ? "" : "&pageToken=" + Uri.EscapeDataString(page)), cancellationToken).ConfigureAwait(false);
                    if (listed.RootElement.TryGetProperty("tables", out var tables))
                        foreach (var table in tables.EnumerateArray())
                            if (!table.TryGetProperty("type", out var kind) || kind.GetString() == "TABLE")
                                names.Add(table.GetProperty("tableReference").GetProperty("tableId").GetString()!);
                    page = listed.RootElement.TryGetProperty("nextPageToken", out var next) ? next.GetString() : null;
                } while (!string.IsNullOrEmpty(page));
                result.Result = names.Where(target.Allows).OrderBy(name => name, StringComparer.Ordinal)
                    .Select(name => new NativeDataSource(name, "table", null)).ToList();
                result.Message = $"{result.Result.Count} tables in dataset {target.Dataset}.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, "Listing BigQuery tables failed", "NATIVE_IMPORT_LIST_FAILED");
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
                using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                var path = target.Tables_Path + "/" + Uri.EscapeDataString(sourceName);
                using var described = await GetNativeJsonAsync(client, path, cancellationToken).ConfigureAwait(false);
                var schema = described.RootElement.GetProperty("schema").GetProperty("fields").EnumerateArray().Select(field => (
                    Name: field.GetProperty("name").GetString()!,
                    Type: field.GetProperty("type").GetString()!.ToUpperInvariant(),
                    Repeated: field.TryGetProperty("mode", out var mode) && mode.GetString() == "REPEATED")).ToList();
                var missing = target.KeyColumns.Where(key => schema.All(column => column.Name != key)).ToList();
                if (missing.Count > 0) throw new ArgumentException($"The table has no column '{missing[0]}' named in keyColumns.");

                var records = new List<NativeRecord>();
                var next = continuationToken;
                do
                {
                    using var listed = await GetNativeJsonAsync(client, path + "/data?maxResults=" + Math.Min(pageSize, MaximumNativePage) +
                        (next == null ? "" : "&pageToken=" + Uri.EscapeDataString(next)), cancellationToken).ConfigureAwait(false);
                    if (listed.RootElement.TryGetProperty("rows", out var rows))
                        foreach (var row in rows.EnumerateArray())
                        {
                            var cells = row.GetProperty("f").EnumerateArray().ToList();
                            var fields = new Dictionary<string, object>(StringComparer.Ordinal);
                            for (var index = 0; index < schema.Count && index < cells.Count; index++)
                                fields[schema[index].Name] = NativeCell(cells[index].GetProperty("v"), schema[index].Type, schema[index].Repeated);
                            records.Add(new NativeRecord(sourceName, Identity(fields, target.KeyColumns), fields));
                        }
                    next = listed.RootElement.TryGetProperty("pageToken", out var token) ? token.GetString() : null;
                    if (string.IsNullOrEmpty(next)) next = null;
                } while (records.Count == 0 && next != null);
                result.Result = new NativeRecordPage(records, next!);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, $"Reading BigQuery table '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        private static string Identity(Dictionary<string, object> fields, string[] keyColumns)
        {
            var parts = (keyColumns.Length > 0 ? keyColumns : fields.Keys.OrderBy(key => key, StringComparer.Ordinal).ToArray())
                .Select(key => new[] { key, fields[key] switch
                {
                    null => null,
                    DateTime time => time.ToString("O", CultureInfo.InvariantCulture),
                    IFormattable value => value.ToString(null, CultureInfo.InvariantCulture),
                    var value => value.ToString()
                } }).ToArray();
            var text = JsonSerializer.Serialize(parts);
            return keyColumns.Length > 0 ? text : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        }

        private static object NativeCell(JsonElement value, string type, bool repeated)
        {
            if (value.ValueKind == JsonValueKind.Null) return null!;
            if (repeated || value.ValueKind != JsonValueKind.String) return value.GetRawText();
            var text = value.GetString()!;
            switch (type)
            {
                case "INTEGER" or "INT64": return long.Parse(text, CultureInfo.InvariantCulture);
                case "FLOAT" or "FLOAT64": return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
                case "BOOLEAN" or "BOOL": return bool.Parse(text);
                case "NUMERIC" or "BIGNUMERIC":
                    return decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var exact) ? exact : (object)text;
                case "TIMESTAMP":
                    // Seconds since the epoch, with microseconds, usually in exponent form.
                    return decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
                        ? DateTime.UnixEpoch.AddTicks((long)(seconds * TimeSpan.TicksPerSecond)) : (object)text;
                default: return text;
            }
        }

        private static async Task<HttpClient> ConnectNativeAsync(NativeTarget target, NativeConnection connection,
            CancellationToken cancellationToken)
        {
            var token = connection.Optional("accessToken");
            if (token == null)
            {
                var json = connection.Require("serviceAccountJson");
                using (var document = JsonDocument.Parse(json))
                {
                    var root = document.RootElement;
                    // The key file names where to sign in; only Google's own address is accepted.
                    if (!root.TryGetProperty("type", out var type) || type.GetString() != "service_account"
                        || root.TryGetProperty("token_uri", out var uri) && uri.GetString() != NativeTokenUri)
                        throw new NativeConnectionRefusedException("'serviceAccountJson' must be a Google service account key using Google's token address.");
                }
                token = await GoogleCredential.FromJson(json).CreateScoped(NativeReadScope)
                    .UnderlyingCredential.GetAccessTokenForRequestAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            await NativeConnectionGuard.EnsurePublicHostAsync(target.Endpoint.DnsSafeHost, cancellationToken).ConfigureAwait(false);
            var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = target.Endpoint, Timeout = NativeImportOptions.ReadTimeout, MaxResponseContentBufferSize = 32 * 1024 * 1024
            };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        private static async Task<JsonDocument> GetNativeJsonAsync(HttpClient client, string path, CancellationToken cancellationToken)
        {
            using var response = await client.GetAsync(path, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new InvalidDataException($"BigQuery answered {(int)response.StatusCode}.");
            return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
        }

        private static bool IsNativeFailure(Exception cause, CancellationToken cancellationToken) =>
            cause is InvalidOperationException or InvalidDataException or ArgumentException or HttpRequestException or JsonException
                or KeyNotFoundException or FormatException or OverflowException || cause.GetType().Name == "TokenResponseException"
            || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

        private static void NativeFailure<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
        {
            var message = NativeConnectionGuard.Explain(cause);
            message = connection?.Redact(message, "accessToken", "serviceAccountJson") ?? message;
            var refused = cause is NativeConnectionRefusedException;
            OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
            result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
        }

        private sealed record NativeTarget(Uri Endpoint, string Project, string Dataset, string[] Tables, string[] KeyColumns)
        {
            public string Tables_Path => $"bigquery/v2/projects/{Project}/datasets/{Dataset}/tables";

            /// <summary>OASIS's own "oasis" tables are never read.</summary>
            public bool Allows(string name) => !string.IsNullOrEmpty(name) && NativeName.IsMatch(name)
                && !name.StartsWith("oasis", StringComparison.OrdinalIgnoreCase)
                && (Tables.Length == 0 || Tables.Contains(name, StringComparer.Ordinal));

            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("BigQuery native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                var project = connection.Require("projectId");
                var dataset = connection.Require("dataset");
                if (!NativeName.IsMatch(project) || !NativeName.IsMatch(dataset) || dataset.Equals("oasis", StringComparison.OrdinalIgnoreCase))
                    throw new NativeConnectionRefusedException("'projectId' and 'dataset' must name another application's dataset.");
                var endpoint = new Uri("https://bigquery.googleapis.com/");
                var other = connection.Optional("endpoint");
                // Another endpoint is only for a local emulator on a development machine.
                if (other != null && (!NativeConnectionGuard.AllowPrivate || !Uri.TryCreate(other, UriKind.Absolute, out endpoint!)))
                    throw new NativeConnectionRefusedException("'endpoint' is not accepted.");
                string[] List(string key) => (connection.Optional(key) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                return new NativeTarget(endpoint, project, dataset, List("tables"), List("keyColumns"));
            }
        }
    }
}
