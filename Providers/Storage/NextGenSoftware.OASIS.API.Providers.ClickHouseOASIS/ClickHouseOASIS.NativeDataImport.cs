#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.ClickHouseOASIS.UnitTests")]
[assembly: InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.ClickHouseOASIS.IntegrationTests")]

namespace NextGenSoftware.OASIS.API.Providers.ClickHouseOASIS
{
    /// <summary>
    /// Reads the tables other applications keep in ClickHouse so NativeDataImportManager can holonize them, over the HTTP
    /// interface with <c>readonly=1</c>. A connection names <c>url</c>, <c>database</c>, <c>username</c>, optional
    /// <c>password</c>, <c>tables</c> and <c>identity</c>.
    /// <para>
    /// ClickHouse does not enforce unique keys, so a row's identity is chosen per table and shows in its native key.
    /// <c>key:[…]</c> uses the sorting key, only when a count over the whole table, limited to
    /// <see cref="UniquenessCheckSeconds"/> seconds, proves it unique. <c>sha256:…</c> is the SHA-256 of the row's canonical
    /// text, used when the key repeats, is missing or the check does not finish; exact duplicate rows then share one holon,
    /// and a changed row imports as a new one. <c>identity</c> = <c>key</c> or <c>hash</c> pins the method, so a later
    /// import cannot silently switch and duplicate every holon.
    /// </para>
    /// </summary>
    public partial class ClickHouseOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private const int MaximumNativeImportBytes = 16 * 1024 * 1024;
        private const int UniquenessCheckSeconds = 10;
        private static readonly string[] NativeConnectionSettings = { "url", "database", "username", "password", "tables", "identity" };

        /// <summary>The handler used to reach a caller's server. Replaced in tests; by default it checks every address before connecting.</summary>
        internal Func<HttpMessageHandler> NativeConnectionHandler { get; set; } = NativeConnectionGuard.CreateGuardedHttpHandler;

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.ClickHouseOASIS;

        public string? DescribeNativeConnection(NativeConnection? connection)
        {
            if (connection == null) return null;
            var target = Parse(connection);
            return "clickhouse://" + target.Server.Authority.ToLowerInvariant() + "/" + target.Database;
        }

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection? connection = null,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = Parse(connection);
                var tables = await TablesAsync(connection!, target, cancellationToken);
                result.Result = tables.Select(table => new NativeDataSource(table.Key, "table", table.Value)).ToList();
                result.Message = $"{result.Result.Count} ClickHouse tables. Rows are identified by the sorting key where it is unique, otherwise by a hash of the row.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                OASISErrorHandling.HandleError(ref result, $"Listing ClickHouse tables failed: {NativeConnectionGuard.Explain(cause)}", cause);
                result.ErrorCode = cause is NativeConnectionRefusedException ? "NATIVE_IMPORT_UNAVAILABLE" : "NATIVE_IMPORT_LIST_FAILED";
            }
            return result;
        }

        public async Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken, int pageSize,
            NativeConnection? connection = null, CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<NativeRecordPage>();
            try
            {
                if (pageSize < 1) throw new ArgumentException("Page size must be at least 1.");
                var target = Parse(connection);
                if (!(await TablesAsync(connection!, target, cancellationToken)).ContainsKey(sourceName))
                    throw new ArgumentException($"'{sourceName}' is not an importable table of this connection.");
                var columns = await ColumnsAsync(connection!, target, sourceName, cancellationToken);
                var keys = columns.Where(column => column.InKey).ToList();
                var table = Quote(target.Database) + "." + Quote(sourceName);
                var limit = Math.Min(pageSize, MaximumNativePage);

                // The token carries the method, so every page of one import identifies rows the same way.
                var token = continuationToken == null ? null : JsonSerializer.Deserialize<PageToken>(continuationToken);
                var byKey = token?.ByKey ?? await UsesKeyAsync(connection!, target, table, keys, cancellationToken);
                if (byKey && keys.Count == 0)
                    throw new ArgumentException("The continuation token does not belong to this table.");

                var parameters = new Dictionary<string, string>();
                var select = string.Join(", ", columns.Select((column, i) => $"{Quote(column.Name)} AS v{i}, toString({Quote(column.Name)}) AS t{i}"));
                string tail;
                if (byKey)
                {
                    var after = "";
                    if (token?.After != null)
                    {
                        if (token.After.Length != keys.Count) throw new ArgumentException("The continuation token does not belong to this table.");
                        for (var i = 0; i < keys.Count; i++) parameters["k" + i] = token.After[i];
                        after = $" WHERE tuple({string.Join(", ", keys.Select(key => Quote(key.Name)))}) > tuple(" +
                            string.Join(", ", keys.Select((key, i) => $"CAST({{k{i}:String}}, {Literal(key.Type)})")) + ")";
                    }
                    tail = $"{after} ORDER BY {string.Join(", ", keys.Select(key => Quote(key.Name)))} LIMIT {limit + 1}";
                }
                else
                {
                    // No key to order by: order by every column's text, and page by position.
                    tail = $" ORDER BY {string.Join(", ", columns.Select((_, i) => "t" + i))} LIMIT {limit + 1} OFFSET {(token?.Offset ?? 0).ToString(CultureInfo.InvariantCulture)}";
                }

                using var answer = await QueryAsync(connection!, target, $"SELECT {select} FROM {table}{tail}", parameters, null, cancellationToken);
                var rows = answer.RootElement.GetProperty("data").EnumerateArray().ToList();
                var records = new List<NativeRecord>();
                string[]? last = null;
                foreach (var row in rows.Take(limit))
                {
                    var text = columns.Select((_, i) => row.GetProperty("t" + i).ValueKind == JsonValueKind.Null ? null : row.GetProperty("t" + i).GetString()).ToArray();
                    string key;
                    if (byKey)
                    {
                        last = keys.Select(k => text[columns.IndexOf(k)] ?? throw new InvalidDataException("A sorting key value is null.")).ToArray();
                        key = "key:" + JsonSerializer.Serialize(last);
                    }
                    else
                    {
                        var canonical = new SortedDictionary<string, string?>(StringComparer.Ordinal);
                        for (var i = 0; i < columns.Count; i++) canonical[columns[i].Name] = text[i];
                        key = "sha256:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(canonical)))).ToLowerInvariant();
                    }
                    records.Add(new NativeRecord(sourceName, key,
                        columns.Select((column, i) => (column.Name, Value: NativeValue(column.Type, row.GetProperty("v" + i))))
                            .ToDictionary(field => field.Name, field => field.Value, StringComparer.Ordinal)));
                }
                var next = rows.Count > limit
                    ? JsonSerializer.Serialize(new PageToken(byKey, byKey ? last : null, byKey ? 0 : (token?.Offset ?? 0) + limit))
                    : null;
                result.Result = new NativeRecordPage(records, next);
                result.Message = byKey
                    ? $"Rows are identified by the unique sorting key ({string.Join(", ", keys.Select(key => key.Name))}). Set identity=key to keep it that way."
                    : "Rows are identified by a hash of their contents: exact duplicates become one holon and a changed row imports as a new one. Set identity=hash to keep it that way.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                OASISErrorHandling.HandleError(ref result, $"Reading ClickHouse table '{sourceName}' failed: {NativeConnectionGuard.Explain(cause)}", cause);
                result.ErrorCode = cause is NativeConnectionRefusedException ? "NATIVE_IMPORT_UNAVAILABLE" : "NATIVE_IMPORT_READ_FAILED";
            }
            return result;
        }

        private sealed record PageToken(bool ByKey, string[]? After, long Offset);
        private sealed record Column(string Name, string Type, bool InKey);
        private sealed record Target(Uri Server, string Database, string? Identity, string[]? Tables);

        private static bool IsNativeFailure(Exception cause, CancellationToken cancellationToken) =>
            cause is InvalidOperationException or InvalidDataException or ArgumentException or HttpRequestException or JsonException
                or KeyNotFoundException or FormatException || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

        private async Task<bool> UsesKeyAsync(NativeConnection connection, Target target, string table, List<Column> keys, CancellationToken cancellationToken)
        {
            if (target.Identity == "hash") return false;
            var unique = false;
            var reason = "the table has no sorting key";
            // A nullable key cannot identify rows.
            if (keys.Count > 0 && keys.All(key => !key.Type.Contains("Nullable(", StringComparison.Ordinal)))
            {
                try
                {
                    using var counted = await QueryAsync(connection, target,
                        $"SELECT count() = uniqExact({string.Join(", ", keys.Select(key => Quote(key.Name)))}) AS u FROM {table}",
                        new Dictionary<string, string>(), UniquenessCheckSeconds, cancellationToken);
                    var value = counted.RootElement.GetProperty("data")[0].GetProperty("u");
                    unique = value.ValueKind == JsonValueKind.Number ? value.GetInt32() == 1 : value.GetString() == "1";
                    reason = "its sorting key repeats";
                }
                catch (InvalidDataException)
                {
                    // Time or memory limit: uniqueness is not proven, so the key is not used.
                    reason = $"uniqueness could not be proven within {UniquenessCheckSeconds} seconds";
                }
            }
            if (!unique && target.Identity == "key")
                throw new ArgumentException($"identity=key was requested but {reason}. Rows already imported by key keep their holons; use identity=hash only for a fresh import.");
            return unique;
        }

        private async Task<Dictionary<string, long?>> TablesAsync(NativeConnection connection, Target target, CancellationToken cancellationToken)
        {
            using var answer = await QueryAsync(connection, target,
                "SELECT name, total_rows FROM system.tables WHERE database = {db:String} AND engine NOT IN ('View','MaterializedView','LiveView','WindowView','Dictionary') " +
                "AND NOT is_temporary AND NOT startsWith(name, 'oasis') AND NOT startsWith(name, '.') ORDER BY name",
                new Dictionary<string, string> { ["db"] = target.Database }, null, cancellationToken);
            var tables = new Dictionary<string, long?>(StringComparer.Ordinal);
            foreach (var row in answer.RootElement.GetProperty("data").EnumerateArray())
            {
                var name = row.GetProperty("name").GetString()!;
                if (target.Tables != null && !target.Tables.Contains(name, StringComparer.Ordinal)) continue;
                var total = row.GetProperty("total_rows");
                tables[name] = total.ValueKind == JsonValueKind.Null ? null
                    : total.ValueKind == JsonValueKind.Number ? total.GetInt64() : long.Parse(total.GetString()!, CultureInfo.InvariantCulture);
            }
            return tables;
        }

        private async Task<List<Column>> ColumnsAsync(NativeConnection connection, Target target, string table, CancellationToken cancellationToken)
        {
            using var answer = await QueryAsync(connection, target,
                "SELECT name, type, is_in_sorting_key AS k FROM system.columns WHERE database = {db:String} AND table = {tb:String} " +
                "AND default_kind NOT IN ('ALIAS','EPHEMERAL') ORDER BY position",
                new Dictionary<string, string> { ["db"] = target.Database, ["tb"] = table }, null, cancellationToken);
            return answer.RootElement.GetProperty("data").EnumerateArray().Select(row =>
            {
                var k = row.GetProperty("k");
                return new Column(row.GetProperty("name").GetString()!, row.GetProperty("type").GetString()!,
                    k.ValueKind == JsonValueKind.Number ? k.GetInt32() == 1 : k.GetString() == "1");
            }).ToList();
        }

        /// <summary>64-bit integers arrive quoted and keep integer precision; decimals keep theirs; nested values stay JSON text.</summary>
        private static object? NativeValue(string type, JsonElement value)
        {
            var inner = type.Replace("LowCardinality(", "").Replace("Nullable(", "").TrimEnd(')');
            return value.ValueKind switch
            {
                JsonValueKind.Null => null,
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.String when (inner is "Int64" or "UInt64") && long.TryParse(value.GetString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var big) => big,
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
                JsonValueKind.Number when value.TryGetDecimal(out var exact) => exact,
                _ => value.GetRawText()
            };
        }

        private static string Quote(string identifier) => "`" + identifier.Replace("\\", "\\\\").Replace("`", "\\`") + "`";
        private static string Literal(string text) => "'" + text.Replace("\\", "\\\\").Replace("'", "\\'") + "'";

        private async Task<JsonDocument> QueryAsync(NativeConnection connection, Target target, string sql,
            IReadOnlyDictionary<string, string> parameters, int? seconds, CancellationToken cancellationToken)
        {
            var query = new StringBuilder("?readonly=1&default_format=JSON&output_format_json_quote_64bit_integers=1&output_format_json_quote_decimals=1&wait_end_of_query=1");
            if (seconds != null) query.Append("&max_execution_time=").Append(seconds.Value.ToString(CultureInfo.InvariantCulture));
            foreach (var parameter in parameters)
                query.Append("&param_").Append(parameter.Key).Append('=').Append(Uri.EscapeDataString(parameter.Value));

            using var http = new HttpClient(NativeConnectionHandler(), disposeHandler: true)
            {
                Timeout = NativeImportOptions.ReadTimeout,
                MaxResponseContentBufferSize = MaximumNativeImportBytes
            };
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(target.Server, query.ToString()))
            { Content = new StringContent(sql, Encoding.UTF8, "text/plain") };
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes(connection.Require("username") + ":" + (connection.Optional("password") ?? ""))));
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new InvalidDataException($"ClickHouse answered {(int)response.StatusCode}.");
            return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken));
        }

        private static Target Parse(NativeConnection? connection)
        {
            if (connection == null)
                throw new NativeConnectionRefusedException("ClickHouse import needs a connection: url, database and username.");
            connection.RequireOnly(NativeConnectionSettings);
            if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server) || server.Scheme != Uri.UriSchemeHttps
                || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                throw new NativeConnectionRefusedException("url must be the https origin of the ClickHouse HTTP interface, for example https://host:8443/.");
            var database = connection.Require("database");
            if (database.Equals("system", StringComparison.OrdinalIgnoreCase) || database.Equals("information_schema", StringComparison.OrdinalIgnoreCase))
                throw new NativeConnectionRefusedException("System databases cannot be imported.");
            connection.Require("username");
            var identity = connection.Optional("identity")?.ToLowerInvariant();
            if (identity is not (null or "auto" or "key" or "hash"))
                throw new NativeConnectionRefusedException("identity must be auto, key or hash.");
            var tables = connection.Optional("tables")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return new Target(server, database, identity == "auto" ? null : identity, tables);
        }
    }
}
