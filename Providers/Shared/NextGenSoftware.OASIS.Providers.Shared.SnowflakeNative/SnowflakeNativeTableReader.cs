#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.SnowflakeOASIS;

public sealed class SnowflakeNativeTableReader : INativeDataQueryProvider
{
    private static readonly Regex NativeAccount = new(@"^[A-Za-z][A-Za-z0-9]*-[A-Za-z0-9_]+$", RegexOptions.CultureInvariant);
    private static readonly Regex NativeIdentifier = new(@"^[A-Z_][A-Z0-9_]{0,126}$", RegexOptions.CultureInvariant);
    private const int NativeRowLimit = 500;
    private const int NativePageByteLimit = 4 * 1024 * 1024;

    public ProviderType NativeDataProviderType => Core.Enums.ProviderType.SnowflakeOASIS;

    public string DescribeNativeConnection(NativeConnection connection) => NativeTable.Parse(connection).Identity;

    public string DescribeVirtualQueryConnection(NativeConnection connection) => DescribeNativeConnection(connection);

    public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        try
        {
            var target = NativeTable.Parse(connection);
            using var timeout = CreateNativeTimeout(cancellationToken);
            using var client = CreateClient(target);
            await VerifyNativeTableAsync(client, target, timeout.Token).ConfigureAwait(false);
            return new OASISResult<IReadOnlyList<NativeDataSource>>(
                [new NativeDataSource(target.Table, "Snowflake base table", null)]) { IsLoaded = true };
        }
        catch (Exception cause) when (IsNativeReadFailure(cause, cancellationToken))
        {
            return NativeReadFailure<IReadOnlyList<NativeDataSource>>(cause, "NATIVE_IMPORT_LIST_FAILED");
        }
    }

    public async Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        try
        {
            var target = NativeTable.Parse(connection);
            if (sourceName != target.Table || pageSize is < 1 or > 1000)
                throw new NativeConnectionRefusedException("Select the configured Snowflake table and a page size from one to 1000.");
            var scope = NativeJsonFile.Scope(target.Identity, []);
            var previous = ParseNativeCursor(continuationToken, scope);
            var limit = Math.Min(pageSize, NativeRowLimit);
            using var timeout = CreateNativeTimeout(cancellationToken);
            using var client = CreateClient(target);
            await VerifyNativeTableAsync(client, target, timeout.Token).ConfigureAwait(false);
            var key = QuoteNative(target.Key);
            var statement = $"SELECT * FROM {target.QualifiedTable}"
                + (previous.HasValue ? $" WHERE {key} > ?" : string.Empty)
                + $" ORDER BY {key} ASC NULLS FIRST LIMIT {limit + 1}";
            var rows = previous is { } anchor
                ? await ExecuteAsync(client, target, statement, limit + 1, timeout.Token,
                    ("FIXED", anchor.ToString(CultureInfo.InvariantCulture))).ConfigureAwait(false)
                : await ExecuteAsync(client, target, statement, limit + 1, timeout.Token).ConfigureAwait(false);
            var keyOrdinal = Array.IndexOf(rows.Columns, target.Key);
            if (keyOrdinal < 0)
                throw new InvalidDataException("The Snowflake table does not expose the selected key.");
            var records = new List<NativeRecord>(limit);
            foreach (var row in rows.Records)
            {
                var actual = row[keyOrdinal] is long value ? value :
                    throw new InvalidDataException("The Snowflake key must be a non-null signed 64-bit integer.");
                if (previous.HasValue && actual <= previous.Value)
                    throw new InvalidDataException("The Snowflake key must be unique across the entire selection.");
                if (records.Count == limit)
                    return NativePage(records, FormattableString.Invariant($"{scope}:{previous}"));

                var fields = new Dictionary<string, object>(StringComparer.Ordinal);
                for (var i = 0; i < rows.Columns.Length; i++)
                    fields.Add(rows.Columns[i], row[i]!);
                records.Add(new NativeRecord(sourceName, FormattableString.Invariant($"[{actual}]"), fields));
                previous = actual;
            }
            return NativePage(records, null);
        }
        catch (Exception cause) when (IsNativeReadFailure(cause, cancellationToken))
        {
            return NativeReadFailure<NativeRecordPage>(cause, "NATIVE_IMPORT_READ_FAILED");
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) => QueryNativeRecordsAsync(
            sourceName, [new KeyValuePair<string, object>(matchField, matchValue)], fields, limit, connection, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
        IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        try
        {
            return QueryNativePredicateRecordsAsync(sourceName, NativeRecordFilter.CaptureEqualities(matches), fields,
                limit, connection, cancellationToken);
        }
        catch (ArgumentException cause)
        {
            return Task.FromResult(NativeReadFailure<IReadOnlyList<NativeRecord>>(cause, "NATIVE_QUERY_INVALID"));
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) => NativeScanQuery.RunAsync(
            this, sourceName, filters, fields, limit, connection, cancellationToken);

    private static HttpClient CreateClient(NativeTable table)
    {
        var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
        {
            BaseAddress = table.Origin,
            MaxResponseContentBufferSize = NativePageByteLimit
        };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", table.Token);
        client.DefaultRequestHeaders.Add("X-Snowflake-Authorization-Token-Type", table.TokenType);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("OASIS-NativeImport/1.0");
        return client;
    }

    private static async Task VerifyNativeTableAsync(HttpClient client, NativeTable table, CancellationToken token)
    {
        var query = $"SELECT TABLE_NAME FROM {QuoteNative(table.Database)}.INFORMATION_SCHEMA.TABLES"
            + " WHERE TABLE_SCHEMA = ? AND TABLE_NAME = ? AND TABLE_TYPE = 'BASE TABLE' LIMIT 2";
        var rows = await ExecuteAsync(client, table, query, 2, token, ("TEXT", table.Schema), ("TEXT", table.Table));
        if (rows.Records.Count != 1 || !Equals(rows.Records[0].SingleOrDefault(), table.Table))
            throw new NativeConnectionRefusedException("The selected Snowflake base table is unavailable.");
    }

    private static async Task<StatementRows> ExecuteAsync(HttpClient client, NativeTable table, string statement,
        int rowLimit, CancellationToken token, params (string Type, string Value)[] bindings)
    {
        const string path = "api/v2/statements";
        var arguments = bindings.Select((b, i) => new { Number = (i + 1).ToString(CultureInfo.InvariantCulture), b })
            .ToDictionary(x => x.Number, x => new { type = x.b.Type, value = x.b.Value }, StringComparer.Ordinal);
        using var submitted = await client.PostAsJsonAsync(path, new
        {
            statement,
            timeout = (int)NativeImportOptions.ReadTimeout.TotalSeconds,
            database = table.Database,
            schema = table.Schema,
            warehouse = table.Warehouse,
            role = table.Role,
            bindings = arguments,
            parameters = new Dictionary<string, string>
            {
                ["TIMEZONE"] = "UTC",
                ["DATE_OUTPUT_FORMAT"] = "YYYY-MM-DD",
                ["TIMESTAMP_NTZ_OUTPUT_FORMAT"] = "YYYY-MM-DD HH24:MI:SS.FF7",
                ["TIMESTAMP_LTZ_OUTPUT_FORMAT"] = "YYYY-MM-DD HH24:MI:SS.FF7 TZH:TZM",
                ["TIMESTAMP_TZ_OUTPUT_FORMAT"] = "YYYY-MM-DD HH24:MI:SS.FF7 TZH:TZM"
            }
        }, token).ConfigureAwait(false);

        var response = await ReadJsonAsync(submitted, token).ConfigureAwait(false);
        var body = response.Body;
        var handle = ReadHandle(body);
        var handlePath = $"{path}/{handle:D}";
        var polls = 0;
        while (response.Pending)
        {
            if (++polls > 20)
                throw new InvalidDataException("The Snowflake statement did not finish within the read budget.");
            await Task.Delay(TimeSpan.FromMilliseconds(500), token).ConfigureAwait(false);
            using var status = await client.GetAsync(handlePath, token).ConfigureAwait(false);
            response = await ReadJsonAsync(status, token).ConfigureAwait(false);
            body = response.Body;
            if (ReadHandle(body) != handle)
                throw new InvalidDataException("Snowflake returned a different statement handle.");
        }

        var metadata = body.GetProperty("resultSetMetaData");
        var columns = metadata.GetProperty("rowType").EnumerateArray()
            .Select(field => (Name: field.GetProperty("name").GetString()!, Type: field.GetProperty("type").GetString()!)).ToArray();
        var partitions = metadata.GetProperty("partitionInfo").GetArrayLength();
        var expectedCount = metadata.GetProperty("numRows").GetInt32();
        if (expectedCount < 0 || expectedCount > rowLimit || partitions > 8 || (expectedCount > 0 && partitions == 0) ||
            columns.Length is < 1 or > 128 || columns.Any(c => string.IsNullOrEmpty(c.Name) || string.IsNullOrEmpty(c.Type)) ||
            columns.Select(c => c.Name).Distinct(StringComparer.Ordinal).Count() != columns.Length)
            throw new InvalidDataException("Snowflake returned an unexpected result shape.");

        var records = new List<object?[]>(expectedCount);
        var bytes = response.Bytes;
        AddRows(body);
        for (var partition = 1; partition < partitions; partition++)
        {
            using var part = await client.GetAsync($"{handlePath}?partition={partition}", token).ConfigureAwait(false);
            var data = await ReadJsonAsync(part, token).ConfigureAwait(false);
            bytes += data.Bytes;
            if (data.Pending || bytes > NativePageByteLimit)
                throw new InvalidDataException("The Snowflake response exceeded its page budget.");
            AddRows(data.Body);
        }
        if (records.Count != expectedCount)
            throw new InvalidDataException("Snowflake returned an incomplete result.");
        return new StatementRows(columns.Select(c => c.Name).ToArray(), records);

        void AddRows(JsonElement payload)
        {
            foreach (var row in payload.GetProperty("data").EnumerateArray())
            {
                if (row.GetArrayLength() != columns.Length || records.Count >= expectedCount)
                    throw new InvalidDataException("Snowflake returned a malformed row.");
                var values = new object?[columns.Length];
                for (var i = 0; i < columns.Length; i++)
                {
                    var cell = row[i];
                    values[i] = cell.ValueKind == JsonValueKind.Null ? null : ReadScalar(cell.GetString()!, columns[i].Type);
                }
                records.Add(values);
            }
        }
    }

    private static Guid ReadHandle(JsonElement body) =>
        Guid.TryParseExact(body.GetProperty("statementHandle").GetString(), "D", out var handle) && handle != Guid.Empty
            ? handle : throw new InvalidDataException("Snowflake returned an invalid statement handle.");

    private static async Task<(bool Pending, JsonElement Body, int Bytes)> ReadJsonAsync(HttpResponseMessage response, CancellationToken token)
    {
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new NativeConnectionRefusedException("Snowflake refused the configured warehouse reader.");
        response.EnsureSuccessStatusCode();
        await using var raw = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var compressed = response.Content.Headers.ContentEncoding.Contains("gzip", StringComparer.OrdinalIgnoreCase);
        await using var input = compressed ? new GZipStream(raw, CompressionMode.Decompress, leaveOpen: true) : null;
        using var content = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = await (input ?? raw).ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false)) != 0)
        {
            if (content.Length + read > NativePageByteLimit)
                throw new InvalidDataException("The Snowflake response exceeded its page budget.");
            content.Write(buffer, 0, read);
        }
        content.Position = 0;
        using var document = await JsonDocument.ParseAsync(content, cancellationToken: token).ConfigureAwait(false);
        return (response.StatusCode == HttpStatusCode.Accepted, document.RootElement.Clone(), (int)content.Length);
    }

    private static bool TryReadExactFixed(string value, out decimal exact)
    {
        if (!decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out exact))
            return false;

        // Snowflake NUMBER has up to 38 digits. Decimal.TryParse can succeed after rounding.
        var decimalPoint = value.IndexOf('.');
        var scale = decimalPoint < 0 ? 0 : value.Length - decimalPoint - 1;
        var format = FormattableString.Invariant($"F{scale}");
        return scale <= 38 && string.Equals(value, exact.ToString(format, CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    private static object ReadScalar(string value, string type) => type switch
    {
        "fixed" when long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var integer) => integer,
        "fixed" when TryReadExactFixed(value, out var exact) => exact,
        "real" when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number) => number,
        "boolean" when bool.TryParse(value, out var boolean) => boolean,
        "date" or "timestamp_ntz" or "timestamp_ltz" or "timestamp_tz" when DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out var timestamp) => timestamp.UtcDateTime,
        _ => value
    };

    private sealed record StatementRows(string[] Columns, List<object?[]> Records);

    private static CancellationTokenSource CreateNativeTimeout(CancellationToken token)
    {
        var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(NativeImportOptions.ReadTimeout);
        return timeout;
    }

    private static string QuoteNative(string identifier) => $"\"{identifier}\"";

    private static long? ParseNativeCursor(string? cursor, string scope)
    {
        if (cursor == null)
            return null;
        var prefix = scope + ":";
        if (!cursor.StartsWith(prefix, StringComparison.Ordinal)
            || !long.TryParse(cursor.AsSpan(prefix.Length), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
            throw new NativeConnectionRefusedException("The Snowflake cursor does not belong to this selection.");
        return value;
    }

    private static OASISResult<NativeRecordPage> NativePage(List<NativeRecord> records, string? next) =>
        new(new NativeRecordPage(records.AsReadOnly(), next!)) { IsLoaded = true };

    private static bool IsNativeReadFailure(Exception cause, CancellationToken token) =>
        cause is HttpRequestException or IOException or InvalidDataException or ArgumentException or InvalidOperationException or OverflowException or JsonException or KeyNotFoundException
        || cause is OperationCanceledException && !token.IsCancellationRequested;

    private static OASISResult<T> NativeReadFailure<T>(Exception cause, string code) => new()
    {
        IsError = true,
        ErrorCount = 1,
        ErrorCode = cause is NativeConnectionRefusedException ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code,
        Message = cause is NativeConnectionRefusedException ? cause.Message : "The selected Snowflake application data could not be read."
    };

    private sealed record NativeTable(string Identity, string Database, string Schema, string Table, string Key,
        string Warehouse, string Role, Uri Origin, string Token, string TokenType)
    {
        internal string QualifiedTable => $"{QuoteNative(Database)}.{QuoteNative(Schema)}.{QuoteNative(Table)}";

        internal static NativeTable Parse(NativeConnection? connection)
        {
            if (connection == null)
                throw new NativeConnectionRefusedException("An explicit Snowflake read-only connection is required.");
            connection.RequireOnly("account", "warehouse", "role", "database", "schema", "table", "key", "token", "programmaticAccessToken");
            var account = connection.Require("account");
            if (account.Length > 128 || !NativeAccount.IsMatch(account))
                throw new NativeConnectionRefusedException("Use the Snowflake organization-account identifier.");

            var database = Identifier(connection.Require("database"));
            var schema = Identifier(connection.Require("schema"));
            var table = Identifier(connection.Require("table"));
            var key = Identifier(connection.Require("key"));
            if (table.StartsWith("OASIS_", StringComparison.Ordinal) || schema == "INFORMATION_SCHEMA")
                throw new NativeConnectionRefusedException("Select a Snowflake application base table.");

            var token = connection.Optional("token");
            var programmatic = connection.Optional("programmaticAccessToken");
            var secret = programmatic ?? token;
            if ((token == null) == (programmatic == null) || secret is not { Length: <= 8192 } ||
                secret.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not ('-' or '_' or '.' or '+' or '/' or '=')))
                throw new NativeConnectionRefusedException("Provide exactly one Snowflake OAuth or programmatic access token.");

            var host = account.Replace('_', '-').ToLowerInvariant();
            var origin = new Uri($"https://{host}.snowflakecomputing.com/");
            var identity = $"snowflake://{origin.Host}/{database}/{schema}/{table}?key={key}";
            return new NativeTable(identity, database, schema, table, key, Identifier(connection.Require("warehouse")),
                Identifier(connection.Require("role")), origin, secret, programmatic == null ? "OAUTH" : "PROGRAMMATIC_ACCESS_TOKEN");
        }

        private static string Identifier(string value)
        {
            if (!NativeIdentifier.IsMatch(value))
                throw new NativeConnectionRefusedException("Snowflake database, schema, table, key, warehouse and role must be uppercase identifiers.");
            return value;
        }
    }
}
