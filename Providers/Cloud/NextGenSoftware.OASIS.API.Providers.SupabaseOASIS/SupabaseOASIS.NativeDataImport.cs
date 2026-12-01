#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SupabaseOASIS
{
    /// <summary>
    /// Native data import: reads another application's Supabase project over its REST API (PostgREST) with GET requests
    /// only. Each exposed table with a primary key is a source and each row a record. There is no configured demo store.
    /// </summary>
    public partial class SupabaseOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private const int MaximumNativeResponseBytes = 16 * 1024 * 1024;
        private static readonly string[] NativeConnectionSettings = { "url", "apiKey", "schema", "tables", "basePath" };
        private static readonly Regex NativeName = new Regex("^[A-Za-z_][A-Za-z0-9_]{0,62}$", RegexOptions.CultureInvariant);

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.SupabaseOASIS;

        public string DescribeNativeConnection(NativeConnection connection)
        {
            if (connection == null) return null!;
            var target = NativeTarget.Parse(connection);
            return $"supabase://{target.Server.Authority.ToLowerInvariant()}/{target.Schema}";
        }

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                var tables = await DescribeNativeTablesAsync(target, connection, cancellationToken).ConfigureAwait(false);
                result.Result = tables.Where(table => table.Value.Count > 0).Select(table => table.Key)
                    .OrderBy(name => name, StringComparer.Ordinal).Select(name => new NativeDataSource(name, "table", null)).ToList();
                result.Message = $"{result.Result.Count} Supabase tables. Tables without a primary key are not offered.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, "Listing Supabase tables failed", "NATIVE_IMPORT_LIST_FAILED");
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
                var tables = await DescribeNativeTablesAsync(target, connection, cancellationToken).ConfigureAwait(false);
                if (sourceName == null || !tables.TryGetValue(sourceName, out var keys) || keys.Count == 0)
                    throw new ArgumentException($"'{sourceName}' is not an importable table (it must be exposed and have a primary key).");
                var limit = Math.Min(pageSize, MaximumNativePage);
                var query = "?select=*&order=" + string.Join(",", keys.Select(key => key + ".asc")) + "&limit=" + (limit + 1);
                if (continuationToken != null) query += "&" + After(keys, continuationToken);
                using var answer = await GetNativeAsync(target, connection, sourceName + query, cancellationToken).ConfigureAwait(false);
                var rows = answer.RootElement.EnumerateArray().ToList();
                var records = rows.Take(limit).Select(row => new NativeRecord(sourceName,
                    JsonSerializer.Serialize(keys.Select(key => KeyText(row.GetProperty(key)))),
                    row.EnumerateObject().ToDictionary(field => field.Name, field => NativeValue(field.Value), StringComparer.Ordinal))).ToList();
                // The token holds the last returned key; the next page starts strictly after it.
                result.Result = new NativeRecordPage(records, rows.Count > limit ? records[^1].NativeKey : null!);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, $"Reading Supabase table '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        /// <summary>Keyset filter "after this primary key", for one or several key columns.</summary>
        private static string After(IReadOnlyList<string> keys, string token)
        {
            var values = JsonSerializer.Deserialize<string[]>(token);
            if (values == null || values.Length != keys.Count || values.Any(value => value == null))
                throw new ArgumentException("The continuation token does not belong to this table.");
            static string Quoted(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
            var branches = keys.Select((key, index) =>
            {
                var parts = keys.Take(index).Select((earlier, i) => $"{earlier}.eq.{Quoted(values[i])}").Append($"{key}.gt.{Quoted(values[index])}").ToList();
                return parts.Count == 1 ? parts[0] : "and(" + string.Join(",", parts) + ")";
            });
            return "or=" + Uri.EscapeDataString("(" + string.Join(",", branches) + ")");
        }

        /// <summary>Exposed tables and their primary-key columns, from the REST API's own description.</summary>
        private static async Task<Dictionary<string, List<string>>> DescribeNativeTablesAsync(NativeTarget target, NativeConnection connection,
            CancellationToken cancellationToken)
        {
            using var description = await GetNativeAsync(target, connection, "", cancellationToken).ConfigureAwait(false);
            var tables = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            if (!description.RootElement.TryGetProperty("definitions", out var definitions)) return tables;
            foreach (var table in definitions.EnumerateObject())
            {
                if (!target.Allows(table.Name) || !table.Value.TryGetProperty("properties", out var properties)) continue;
                tables[table.Name] = properties.EnumerateObject()
                    .Where(column => NativeName.IsMatch(column.Name) && column.Value.TryGetProperty("description", out var text)
                        && (text.GetString() ?? "").Contains("<pk/>", StringComparison.Ordinal))
                    .Select(column => column.Name).ToList();
            }
            return tables;
        }

        private static async Task<JsonDocument> GetNativeAsync(NativeTarget target, NativeConnection connection, string path,
            CancellationToken cancellationToken)
        {
            await NativeConnectionGuard.EnsurePublicHostAsync(target.Server.DnsSafeHost, cancellationToken).ConfigureAwait(false);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                Timeout = NativeImportOptions.ReadTimeout,
                MaxResponseContentBufferSize = MaximumNativeResponseBytes
            };
            var key = connection.Require("apiKey");
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(target.Server, target.BasePath + path));
            request.Headers.Add("apikey", key);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            request.Headers.Add("Accept-Profile", target.Schema);
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new InvalidDataException($"Supabase answered {(int)response.StatusCode}.");
            return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
        }

        private static string KeyText(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();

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
            message = connection?.Redact(message, "apiKey") ?? message;
            var refused = cause is NativeConnectionRefusedException;
            OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
            result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
        }

        private sealed record NativeTarget(Uri Server, string BasePath, string Schema, string[] Tables)
        {
            /// <summary>OASIS's own oasis_ tables are never read.</summary>
            public bool Allows(string name) => NativeName.IsMatch(name) && !name.StartsWith("oasis_", StringComparison.OrdinalIgnoreCase)
                && (Tables.Length == 0 || Tables.Contains(name, StringComparer.Ordinal));

            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("Supabase native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var server)
                    || !(server.Scheme == Uri.UriSchemeHttps || server.Scheme == Uri.UriSchemeHttp && NativeConnectionGuard.AllowPrivate)
                    || !string.IsNullOrEmpty(server.UserInfo) || server.AbsolutePath != "/" || server.Query.Length > 0)
                    throw new NativeConnectionRefusedException("url must be the https origin of a Supabase project; send the key as apiKey.");
                var schema = connection.Optional("schema") ?? "public";
                if (!NativeName.IsMatch(schema)) throw new NativeConnectionRefusedException("'schema' must be a schema name.");
                var basePath = "rest/v1/";
                if (connection.ContainsKey("basePath"))
                {
                    if (!NativeConnectionGuard.AllowPrivate)
                        throw new NativeConnectionRefusedException("'basePath' is only for a local PostgREST.");
                    basePath = connection["basePath"];
                }
                return new NativeTarget(server, basePath, schema,
                    (connection.Optional("tables") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }
    }
}
