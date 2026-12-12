#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS;

public partial class CloudflareD1OASIS : INativeDataQueryProvider
{
    private const string ApplicationTables =
        "SELECT name FROM pragma_table_list WHERE schema = 'main' AND type = 'table' " +
        "AND lower(name) NOT GLOB 'sqlite_*' AND lower(name) NOT GLOB '_cf_*' " +
        "AND lower(name) NOT IN ('oasis_records_v2', 'oasis_avatars', 'oasis_avatar_details', 'oasis_holons')";

    public ProviderType NativeDataProviderType => Core.Enums.ProviderType.CloudflareD1OASIS;

    public string? DescribeNativeConnection(NativeConnection? connection)
    {
        if (connection == null)
            return null;
        var (account, database, _) = ReadSettings(connection);
        return $"d1://{account}/{database}";
    }

    public string DescribeVirtualQueryConnection(NativeConnection? connection) =>
        DescribeNativeConnection(connection) ??
        throw new NativeConnectionRefusedException("D1 virtual mapping requires a saved source connection.");

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        WithNativeBackendAsync<IReadOnlyList<NativeDataSource>>(connection, async (backend, token) =>
        {
            var tables = await backend.QueryAsync(ApplicationTables + " ORDER BY name COLLATE BINARY",
                Array.Empty<string>(), token);
            var sources = new List<NativeDataSource>();
            foreach (var table in tables)
            {
                var name = table["name"].GetString()!;
                if (await FindKeyAsync(backend, name, token) is not null)
                    sources.Add(new NativeDataSource(name, "table"));
            }
            return sources;
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        WithNativeBackendAsync(connection, async (backend, token) =>
        {
            if (string.IsNullOrWhiteSpace(sourceName) || sourceName.Length > 128 || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select a D1 application table and a page size from 1 to 1000.");
            var tables = await backend.QueryAsync(ApplicationTables + " AND name = ?", new[] { sourceName }, token);
            if (tables.Count != 1 || await FindKeyAsync(backend, sourceName, token) is not { } key)
                throw new ArgumentException("Select a D1 application table with a single TEXT or INTEGER primary key.");

            var parameters = new List<string>();
            var keySql = QuoteIdentifier(key.Name);
            var where = "";
            if (continuationToken != null)
            {
                if (key.Integer && !long.TryParse(continuationToken, NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture, out _))
                    throw new ArgumentException("Invalid D1 integer continuation token.");

                where = key.Integer ? $" WHERE {keySql} > CAST(? AS INTEGER)" : $" WHERE {keySql} COLLATE BINARY > ?";
                parameters.Add(continuationToken);
            }
            parameters.Add(((long)pageSize + 1).ToString(CultureInfo.InvariantCulture));

            var select = $"SELECT *, CAST({keySql} AS TEXT) AS {QuoteIdentifier(key.Alias)}, " +
                $"typeof({keySql}) AS {QuoteIdentifier(key.StorageAlias)} FROM {QuoteIdentifier(sourceName)}" +
                $"{where} ORDER BY {keySql} COLLATE BINARY LIMIT CAST(? AS INTEGER)";
            var rows = await backend.QueryAsync(select, parameters.ToArray(), token);
            var records = new List<NativeRecord>();
            foreach (var row in rows.Take(pageSize))
            {
                var keyValue = row[key.Alias].GetString();
                var storage = row[key.StorageAlias].GetString();
                if (string.IsNullOrWhiteSpace(keyValue) || storage != (key.Integer ? "integer" : "text"))
                    throw new InvalidDataException("A D1 row has a null, empty or differently typed primary key.");

                row.Remove(key.Alias);
                row.Remove(key.StorageAlias);
                var fields = row.ToDictionary(pair => pair.Key,
                    pair => pair.Key == key.Name && key.Integer
                        ? long.Parse(keyValue, CultureInfo.InvariantCulture)
                        : NativeScalar(pair.Value), StringComparer.Ordinal);
                records.Add(new NativeRecord(sourceName, keyValue, fields!));
            }

            return new NativeRecordPage(records, rows.Count > pageSize ? records[^1].NativeKey : null);
        }, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, new[] { new KeyValuePair<string, object>(matchField, matchValue) },
            fields, limit, connection, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
        IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        try
        {
            return QueryNativePredicateRecordsAsync(sourceName, NativeRecordFilter.CaptureEqualities(matches),
                fields, limit, connection, cancellationToken);
        }
        catch (ArgumentException)
        {
            return Task.FromResult(Error<IReadOnlyList<NativeRecord>>("NATIVE_QUERY_INVALID", "Select one to eight typed source predicates."));
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        NativeScanQuery.RunAsync(this, sourceName, filters, fields, limit, connection, cancellationToken);

    private readonly record struct D1NativeKey(string Name, bool Integer, string Alias, string StorageAlias);

    private static async Task<D1NativeKey?> FindKeyAsync(D1KeyValueBackend backend, string name, CancellationToken token)
    {
        if (name.Length > 128)
            return null;
        var columns = await backend.QueryAsync("SELECT name, type, pk FROM pragma_table_xinfo(?)",
            new[] { name }, token);
        var primary = columns.Where(column => column["pk"].GetInt32() > 0).ToArray();
        if (primary.Length != 1)
            return null;

        var type = primary[0]["type"].GetString()?.ToUpperInvariant();
        if (type is not ("TEXT" or "INTEGER"))
            return null;

        var columnNames = columns.Select(column => column["name"].GetString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var alias = "oasis_native_key";
        while (columnNames.Contains(alias))
            alias += "_";
        var storageAlias = "oasis_native_storage";
        while (columnNames.Contains(storageAlias))
            storageAlias += "_";
        return new D1NativeKey(primary[0]["name"].GetString()!, type == "INTEGER", alias, storageAlias);
    }

    private async Task<OASISResult<T>> WithNativeBackendAsync<T>(NativeConnection? connection,
        Func<D1KeyValueBackend, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            if (connection == null)
                return new OASISResult<T>(await read((D1KeyValueBackend)Backend, deadline.Token)) { IsLoaded = true };

            var (account, database, apiToken) = ReadSettings(connection);
            using var backend = D1KeyValueBackend.ForCloud(account, database, apiToken);
            return new OASISResult<T>(await read(backend, deadline.Token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException cause)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
        }
        catch (ArgumentException cause)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", cause.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The D1 read exceeded its configured deadline.");
        }
        catch (Exception cause) when (cause is HttpRequestException or InvalidDataException or JsonException or
                InvalidOperationException or FormatException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The D1 source could not be read.");
        }
    }

    private static (string Account, string Database, string ApiToken) ReadSettings(NativeConnection connection)
    {
        connection.RequireOnly("accountId", "databaseId", "apiToken");
        var account = connection.Require("accountId");
        var database = connection.Require("databaseId");
        if (account.Length != 32 || !account.All(Uri.IsHexDigit) || !Guid.TryParseExact(database, "D", out var id))
            throw new NativeConnectionRefusedException("Supply a D1 account ID and a database UUID.");

        return (account.ToLowerInvariant(), id.ToString("D"), connection.Require("apiToken"));
    }

    private static string QuoteIdentifier(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";

    private static object? NativeScalar(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.String => value.GetString(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number when value.TryGetDecimal(out var number) => number,
        _ => value.GetRawText()
    };

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
}
