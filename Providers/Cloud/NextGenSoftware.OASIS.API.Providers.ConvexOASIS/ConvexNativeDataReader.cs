#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.ConvexOASIS;

/// <summary>Reads caller-selected Convex table documents from a consistent native snapshot.</summary>
public sealed class ConvexNativeDataReader : INativeDataQueryProvider
{
    private static readonly Regex Identifier = new(@"\A[A-Za-z_][A-Za-z0-9_]{0,127}\z", RegexOptions.CultureInvariant);

    public ProviderType NativeDataProviderType => ProviderType.ConvexOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) =>
        Settings.Capture(connection).Endpoint.GetLeftPart(UriPartial.Authority);

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            _ = await ReadPageAsync(settings, client, null, 1, token);
            return [new NativeDataSource(settings.TableName, "Convex table snapshot")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, (settings, client, token) =>
        {
            if (sourceName != settings.TableName || pageSize is < 1 or > 1000 ||
                continuationToken is { Length: < 1 or > 24000 })
                throw new ArgumentException("Select the configured Convex table and a valid results page.");
            return ReadPageAsync(settings, client, continuationToken, pageSize, token);
        }, cancellationToken);

    private static async Task<NativeRecordPage> ReadPageAsync(Settings settings, HttpClient client, string? continuation,
        int size, CancellationToken token)
    {
        var position = continuation == null ? new Position(settings.TableName, null, null, 0) : Position.Decode(continuation);
        if (position.Table != settings.TableName)
            throw new ArgumentException("The continuation belongs to a different Convex table.");
        var records = new List<NativeRecord>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        for (var request = 0; request < 16; request++)
        {
            var path = "api/list_snapshot?format=json&tableName=" + Uri.EscapeDataString(settings.TableName);
            if (position.Snapshot is { } snapshot)
                path += "&snapshot=" + snapshot.ToString(CultureInfo.InvariantCulture);
            if (position.Cursor is { } cursor)
                path += "&cursor=" + Uri.EscapeDataString(cursor);

            using var response = await client.GetAsync(path, token);
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
            var page = document.RootElement;
            var fixedSnapshot = page.GetProperty("snapshot").GetInt64();
            if (fixedSnapshot <= 0 || (position.Snapshot.HasValue && position.Snapshot.Value != fixedSnapshot))
                throw new InvalidDataException("The Convex export returned a different snapshot.");

            var values = page.GetProperty("values");
            if (position.Offset > values.GetArrayLength())
                throw new InvalidDataException("The Convex offset is outside its snapshot page.");
            var offset = position.Offset;
            while (offset < values.GetArrayLength() && records.Count < size)
                records.Add(ReadRecord(settings.TableName, values[offset++], keys));

            if (offset < values.GetArrayLength())
                return new NativeRecordPage(records, new Position(settings.TableName, fixedSnapshot, position.Cursor, offset).Encode());
            if (!page.GetProperty("hasMore").GetBoolean())
                return new NativeRecordPage(records, null);

            var next = page.GetProperty("cursor").GetString();
            if (next is not { Length: >= 1 and <= 16000 } || next == position.Cursor)
                throw new InvalidDataException("Convex export did not advance its cursor.");
            position = new Position(settings.TableName, fixedSnapshot, next, 0);
            if (records.Count != 0)
                return new NativeRecordPage(records, position.Encode());
        }

        throw new InvalidDataException("Convex returned too many empty pages without finishing the snapshot.");
    }

    private static NativeRecord ReadRecord(string table, JsonElement row, HashSet<string> seen)
    {
        var id = row.GetProperty("_id").GetString();
        if (row.GetProperty("_table").GetString() != table || row.GetProperty("_component").GetString() != "" ||
            id is not { Length: >= 1 and <= 512 } || !seen.Add(id))
            throw new InvalidDataException("Convex export returned a duplicate or out-of-scope record.");

        var fields = row.EnumerateObject()
            .Where(field => !field.Name.StartsWith('_') || field.Name is "_id" or "_creationTime")
            .ToDictionary(field => field.Name, field => ToField(field.Value), StringComparer.Ordinal);
        return new NativeRecord(table, id, fields);
    }

    private sealed record Position(string Table, long? Snapshot, string? Cursor, int Offset)
    {
        public string Encode() => Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(this));

        public static Position Decode(string continuation)
        {
            var position = JsonSerializer.Deserialize<Position>(Convert.FromBase64String(continuation));
            if (position == null || position.Snapshot is not > 0 || position.Offset is < 0 or > 10000 ||
                position.Cursor is { Length: < 1 or > 16000 })
                throw new ArgumentException("Invalid Convex snapshot continuation.");
            return position;
        }
    }

    private static object ToField(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number when value.TryGetDouble(out var real) && double.IsFinite(real) => real,
        JsonValueKind.Null => null!,
        _ => value.Clone()
    };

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

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Settings.Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = settings.Endpoint,
                MaxResponseContentBufferSize = 24 * 1024 * 1024
            };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Convex", settings.Secret);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            return new OASISResult<T>(await read(settings, client, deadline.Token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException cause)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Convex table read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or HttpRequestException
            or JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The selected Convex table could not be read.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string TableName, string Secret)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
                string.IsNullOrEmpty(endpoint.Host) || !string.IsNullOrEmpty(endpoint.UserInfo) ||
                endpoint.AbsolutePath != "/" || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 ||
                !(endpoint.Scheme == "https" || (endpoint.Scheme == "http" && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
                throw new NativeConnectionRefusedException("Provide an HTTPS Convex origin.");

            var table = connection.Require("tableName");
            var secret = connection.Require("deployKey");
            if (!Identifier.IsMatch(table) || table.StartsWith('_') || table.StartsWith("oasis_", StringComparison.OrdinalIgnoreCase) ||
                secret.Length > 4096 || secret.Any(char.IsControl))
                throw new ArgumentException("Provide an application table and a Convex export key.");
            return new Settings(endpoint, table, secret);
        }
    }
}
