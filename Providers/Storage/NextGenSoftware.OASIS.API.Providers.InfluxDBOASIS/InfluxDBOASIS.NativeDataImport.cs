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

namespace NextGenSoftware.OASIS.API.Providers.InfluxDBOASIS
{
    /// <summary>
    /// Native data import: reads another application's InfluxDB 2 bucket with read-only Flux queries. Each measurement is
    /// a source and each point a record identified by its time and tags. There is no configured demo store.
    /// </summary>
    public partial class InfluxDBOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private const int MaximumNativeResponseBytes = 16 * 1024 * 1024;
        private static readonly string[] NativeConnectionSettings = { "url", "token", "org", "bucket", "measurements" };

        // InfluxDB times carry nanoseconds, which .NET dates cannot hold; the token is checked as text and used as sent.
        private static readonly System.Text.RegularExpressions.Regex NativeTime = new System.Text.RegularExpressions.Regex(
            "^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}([.][0-9]{1,9})?Z$");

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.InfluxDBOASIS;

        public string DescribeNativeConnection(NativeConnection connection)
        {
            if (connection == null) return null!;
            var target = NativeTarget.Parse(connection);
            return $"influxdb://{target.Server.Authority.ToLowerInvariant()}/{target.Org}/{target.Bucket}";
        }

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                var rows = await QueryNativeAsync(target, connection,
                    $"import \"influxdata/influxdb/schema\"\nschema.measurements(bucket: {Flux(target.Bucket)}, start: 0)",
                    cancellationToken).ConfigureAwait(false);
                result.Result = rows.Select(row => (string)row["_value"]).Where(target.Allows)
                    .OrderBy(name => name, StringComparer.Ordinal).Select(name => new NativeDataSource(name, "measurement", null)).ToList();
                result.Message = $"{result.Result.Count} InfluxDB measurements in bucket '{target.Bucket}'.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, "Listing InfluxDB measurements failed", "NATIVE_IMPORT_LIST_FAILED");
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
                    throw new ArgumentException($"'{sourceName}' is not an importable measurement of this connection.");
                var limit = Math.Min(pageSize, MaximumNativePage);

                var tags = (await QueryNativeAsync(target, connection,
                        $"import \"influxdata/influxdb/schema\"\nschema.measurementTagKeys(bucket: {Flux(target.Bucket)}, measurement: {Flux(sourceName)}, start: 0)",
                        cancellationToken).ConfigureAwait(false))
                    .Select(row => (string)row["_value"]).Where(name => !name.StartsWith('_')).OrderBy(name => name, StringComparer.Ordinal).ToList();

                // The token is the last returned time and how many points of that time have been returned.
                var from = "0";
                var skip = 0;
                if (continuationToken != null)
                {
                    var token = JsonSerializer.Deserialize<string[]>(continuationToken);
                    if (token == null || token.Length != 2 || !NativeTime.IsMatch(token[0] ?? ""))
                        throw new ArgumentException("The continuation token does not belong to this measurement.");
                    from = token[0];
                    skip = int.Parse(token[1], CultureInfo.InvariantCulture);
                }
                var order = string.Join(", ", new[] { "_time" }.Concat(tags).Select(Flux));
                var query =
                    $"from(bucket: {Flux(target.Bucket)}) |> range(start: {from}, stop: 2262-01-01T00:00:00Z) " +
                    $"|> filter(fn: (r) => r._measurement == {Flux(sourceName)}) " +
                    "|> pivot(rowKey: [\"_time\"], columnKey: [\"_field\"], valueColumn: \"_value\") " +
                    $"|> group() |> sort(columns: [{order}]) |> limit(n: {limit + 1}, offset: {skip})";
                var rows = await QueryNativeAsync(target, connection, query, cancellationToken).ConfigureAwait(false);

                var records = new List<NativeRecord>();
                foreach (var row in rows.Take(limit))
                {
                    var fields = row.Where(field => field.Key is not ("result" or "table" or "_start" or "_stop" or "_measurement" or ""))
                        .ToDictionary(field => field.Key == "_time" ? "time" : field.Key, field => field.Value, StringComparer.Ordinal);
                    var key = JsonSerializer.Serialize(new[] { (string)row["_time"] }.Concat(tags.Where(tag => row.ContainsKey(tag) && row[tag] != null)
                        .Select(tag => tag + "=" + (string)row[tag])).ToArray());
                    records.Add(new NativeRecord(sourceName, key, fields));
                }
                string? next = null;
                if (rows.Count > limit)
                {
                    var last = (string)rows[limit - 1]["_time"];
                    var sameTime = rows.Take(limit).Count(row => (string)row["_time"] == last);
                    next = JsonSerializer.Serialize(new[] { last, (last == from ? skip + sameTime : sameTime).ToString(CultureInfo.InvariantCulture) });
                }
                result.Result = new NativeRecordPage(records, next!);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, $"Reading InfluxDB measurement '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        /// <summary>A Flux string literal.</summary>
        private static string Flux(string value) =>
            "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("${", "\\${").Replace("\n", "\\n").Replace("\r", "\\r") + "\"";

        private static async Task<List<Dictionary<string, object>>> QueryNativeAsync(NativeTarget target, NativeConnection connection,
            string flux, CancellationToken cancellationToken)
        {
            await NativeConnectionGuard.EnsurePublicHostAsync(target.Server.DnsSafeHost, cancellationToken).ConfigureAwait(false);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                Timeout = NativeImportOptions.ReadTimeout,
                MaxResponseContentBufferSize = MaximumNativeResponseBytes
            };
            using var request = new HttpRequestMessage(HttpMethod.Post,
                new Uri(target.Server, "api/v2/query?org=" + Uri.EscapeDataString(target.Org)));
            request.Headers.Authorization = new AuthenticationHeaderValue("Token", connection.Require("token"));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/csv"));
            request.Content = new StringContent(JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["query"] = flux, ["type"] = "flux",
                ["dialect"] = new Dictionary<string, object> { ["header"] = true, ["annotations"] = new[] { "datatype" } }
            }), Encoding.UTF8, "application/json");
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new InvalidDataException($"InfluxDB answered {(int)response.StatusCode}.");
            return ParseNativeCsv(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        }

        /// <summary>InfluxDB's annotated CSV: a "#datatype" row, a header row, then data; tables are separated by blank lines.</summary>
        internal static List<Dictionary<string, object>> ParseNativeCsv(string csv)
        {
            var rows = new List<Dictionary<string, object>>();
            string[]? types = null, names = null;
            foreach (var cells in CsvRecords(csv))
            {
                if (cells.Count == 1 && cells[0].Length == 0) { types = names = null; continue; }
                if (cells[0] == "#datatype") { types = cells.ToArray(); names = null; continue; }
                if (cells[0].StartsWith('#')) continue;
                if (names == null) { names = cells.ToArray(); continue; }
                if (names.Contains("error")) throw new InvalidDataException("InfluxDB reported an error for the query.");
                var row = new Dictionary<string, object>(StringComparer.Ordinal);
                for (var index = 1; index < cells.Count && index < names.Length; index++)
                    row[names[index]] = CsvValue(types?[index] ?? "string", cells[index]);
                rows.Add(row);
            }
            return rows;
        }

        private static object CsvValue(string type, string text)
        {
            if (text.Length == 0) return null!;
            return type switch
            {
                "boolean" => bool.Parse(text),
                "long" => long.Parse(text, CultureInfo.InvariantCulture),
                "unsignedLong" => decimal.Parse(text, CultureInfo.InvariantCulture),
                "double" => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
                    ? number : (object)text,
                _ => text
            };
        }

        private static IEnumerable<List<string>> CsvRecords(string csv)
        {
            var cells = new List<string>();
            var cell = new StringBuilder();
            var quoted = false;
            for (var index = 0; index < csv.Length; index++)
            {
                var character = csv[index];
                if (quoted)
                {
                    if (character != '"') cell.Append(character);
                    else if (index + 1 < csv.Length && csv[index + 1] == '"') { cell.Append('"'); index++; }
                    else quoted = false;
                }
                else if (character == '"') quoted = true;
                else if (character == ',') { cells.Add(cell.ToString()); cell.Clear(); }
                else if (character == '\n')
                {
                    cells.Add(cell.ToString()); cell.Clear();
                    yield return cells;
                    cells = new List<string>();
                }
                else if (character != '\r') cell.Append(character);
            }
            if (cell.Length > 0 || cells.Count > 0) { cells.Add(cell.ToString()); yield return cells; }
        }

        private static bool IsNativeFailure(Exception cause, CancellationToken cancellationToken) =>
            cause is InvalidOperationException or InvalidDataException or ArgumentException or HttpRequestException or JsonException
                or FormatException or KeyNotFoundException or OverflowException
                || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

        private static void NativeFailure<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
        {
            var message = NativeConnectionGuard.Explain(cause);
            message = connection?.Redact(message, "token") ?? message;
            var refused = cause is NativeConnectionRefusedException;
            OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
            result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
        }

        private sealed record NativeTarget(Uri Server, string Org, string Bucket, string[] Measurements)
        {
            /// <summary>OASIS's own oasis_ measurements are never read.</summary>
            public bool Allows(string name) => !string.IsNullOrEmpty(name) && !name.StartsWith("oasis_", StringComparison.OrdinalIgnoreCase)
                && (Measurements.Length == 0 || Measurements.Contains(name, StringComparer.Ordinal));

            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("InfluxDB native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server)
                    || !(server.Scheme == Uri.UriSchemeHttps || server.Scheme == Uri.UriSchemeHttp && NativeConnectionGuard.AllowPrivate)
                    || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                    throw new NativeConnectionRefusedException("url must be the https origin of an InfluxDB server; send the token separately.");
                var bucket = connection.Require("bucket");
                if (bucket.StartsWith('_')) throw new NativeConnectionRefusedException("System buckets cannot be imported.");
                return new NativeTarget(server, connection.Require("org"), bucket,
                    (connection.Optional("measurements") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }
    }
}
