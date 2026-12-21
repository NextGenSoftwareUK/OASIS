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
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS
{
    internal sealed class D1KeyValueBackend : IKeyValueBackend, IDisposable
    {
        private const string Table = "oasis_records_v2";
        private static readonly string[] LegacyTables = { "oasis_avatars", "oasis_avatar_details", "oasis_holons" };
        private readonly HttpClient _http;
        private readonly Uri _endpoint;
        private readonly bool _raw;

        private D1KeyValueBackend(Uri endpoint, string? token, bool raw)
        {
            _endpoint = endpoint;
            _raw = raw;
            _http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
            if (token != null) _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        internal static D1KeyValueBackend ForCloud(string accountId, string databaseId, string apiToken)
        {
            Require(accountId, nameof(accountId)); Require(databaseId, nameof(databaseId)); Require(apiToken, nameof(apiToken));
            return new D1KeyValueBackend(new Uri("https://api.cloudflare.com/client/v4/accounts/" +
                Uri.EscapeDataString(accountId) + "/d1/database/" + Uri.EscapeDataString(databaseId) + "/query"), apiToken, false);
        }

        internal static D1KeyValueBackend ForLocalExplorer(Uri explorerApi, string databaseId)
        {
            Require(databaseId, nameof(databaseId));
            if (explorerApi == null || !explorerApi.IsAbsoluteUri || !explorerApi.IsLoopback ||
                (explorerApi.Scheme != Uri.UriSchemeHttp && explorerApi.Scheme != Uri.UriSchemeHttps) ||
                !explorerApi.AbsolutePath.EndsWith("/api/", StringComparison.Ordinal) || !string.IsNullOrEmpty(explorerApi.Query) ||
                !string.IsNullOrEmpty(explorerApi.Fragment) || !string.IsNullOrEmpty(explorerApi.UserInfo))
                throw new ArgumentException("An explicit loopback Explorer API root ending in /api/ is required.", nameof(explorerApi));
            return new D1KeyValueBackend(new Uri(explorerApi, "d1/database/" +
                Uri.EscapeDataString(databaseId) + "/raw"), null, true);
        }

        private static void Require(string value, string name)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("A nonempty D1 value is required.", name);
        }

        internal async Task<List<Dictionary<string, JsonElement>>> QueryAsync(string sql, string[] parameters, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            using var content = new StringContent(JsonSerializer.Serialize(new { sql, @params = parameters }), Encoding.UTF8, "application/json");
            using var response = await _http.PostAsync(_endpoint, content, ct);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException("Cloudflare D1 SQL request failed with HTTP " + (int)response.StatusCode + ".");
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var root = document.RootElement;
            if (!root.GetProperty("success").GetBoolean())
                throw new InvalidDataException("Cloudflare D1 returned an unsuccessful SQL response.");
            var result = new List<Dictionary<string, JsonElement>>();
            foreach (var batch in root.GetProperty("result").EnumerateArray())
            {
                if (!batch.GetProperty("success").GetBoolean())
                    throw new InvalidDataException("Cloudflare D1 returned an unsuccessful SQL statement.");
                var rows = batch.GetProperty("results");
                if (_raw)
                {
                    var columns = rows.GetProperty("columns").EnumerateArray().Select(x => x.GetString() ?? throw new InvalidDataException("D1 column name is null.")).ToArray();
                    foreach (var values in rows.GetProperty("rows").EnumerateArray())
                    {
                        if (values.GetArrayLength() != columns.Length)
                            throw new InvalidDataException("Cloudflare D1 raw column/value cardinality differs.");
                        var row = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
                        for (int i = 0; i < columns.Length; i++) row.Add(columns[i], values[i].Clone());
                        result.Add(row);
                    }
                }
                else
                {
                    foreach (var value in rows.EnumerateArray())
                    {
                        var row = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
                        foreach (var property in value.EnumerateObject()) row.Add(property.Name, property.Value.Clone());
                        result.Add(row);
                    }
                }
            }
            return result;
        }

        public async Task VerifyAsync(CancellationToken cancellationToken = default)
        {
            // Never silently hide the former three-table store behind a new empty record catalogue.
            var legacy = await QueryAsync("SELECT name FROM sqlite_master WHERE type='table' AND name IN ('oasis_avatars','oasis_avatar_details','oasis_holons')", Array.Empty<string>(), cancellationToken);
            foreach (var row in legacy)
            {
                var table = row["name"].GetString() ?? throw new InvalidDataException("D1 table name is null.");
                if (!LegacyTables.Contains(table, StringComparer.Ordinal)) throw new InvalidDataException("Unexpected legacy D1 table identity.");
                var present = await QueryAsync("SELECT 1 AS present FROM " + table + " LIMIT 1", Array.Empty<string>(), cancellationToken);
                if (present.Count != 0)
                    throw new InvalidOperationException("CLOUDFLARE_D1_LEGACY_MIGRATION_REQUIRED: populated legacy tables are preserved and require an explicit reviewed migration before using the canonical record catalogue.");
            }
            await QueryAsync("CREATE TABLE IF NOT EXISTS " + Table + " (record_key TEXT NOT NULL PRIMARY KEY, record_value TEXT NOT NULL)", Array.Empty<string>(), cancellationToken);
        }

        public async Task<string> GetAsync(string key, CancellationToken cancellationToken = default)
        {
            var rows = await QueryAsync("SELECT record_value FROM " + Table + " WHERE record_key = ?", new[] { key }, cancellationToken);
            return rows.Count == 0 ? null : rows.Single()["record_value"].GetString() ?? throw new InvalidDataException("D1 record value is null.");
        }

        public async Task PutAsync(string key, string value, CancellationToken cancellationToken = default)
        {
            await QueryAsync("INSERT INTO " + Table + " (record_key,record_value) VALUES (?,?) ON CONFLICT(record_key) DO UPDATE SET record_value=excluded.record_value", new[] { key, value }, cancellationToken);
        }

        public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            await QueryAsync("DELETE FROM " + Table + " WHERE record_key = ?", new[] { key }, cancellationToken);
        }

        public async Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken = default)
        {
            // Escape SQLite glob metacharacters; canonical ASCII key prefixes retain the primary-key prefix scan.
            var pattern = prefix.Replace("[", "[[]").Replace("*", "[*]").Replace("?", "[?]") + "*";
            var rows = await QueryAsync("SELECT record_key FROM " + Table + " WHERE record_key GLOB ? ORDER BY record_key COLLATE BINARY", new[] { pattern }, cancellationToken);
            return rows.Select(row => row["record_key"].GetString() ?? throw new InvalidDataException("D1 record key is null.")).ToArray();
        }

        public void Dispose() => _http.Dispose();
    }
}
