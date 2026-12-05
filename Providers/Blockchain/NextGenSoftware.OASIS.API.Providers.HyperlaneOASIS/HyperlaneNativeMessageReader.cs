#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.HyperlaneOASIS;

/// <summary>Reads exact native message records from the Hyperlane Explorer index.</summary>
public sealed class HyperlaneNativeMessageReader : INativeDataQueryProvider
{
    private const string Source = "messages";
    private const int MaxMessages = 16;
    private static readonly Uri Endpoint = new("https://explorer4.hasura.app/v1/graphql");
    public ProviderType NativeDataProviderType => ProviderType.HyperlaneOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        Capture(connection);
        return Endpoint.AbsoluteUri;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadMessageAsync(client, settings.Ids[0], token);
            return [new NativeDataSource(Source, "Hyperlane Explorer message delivery records")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the messages source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Ids.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadMessageAsync(client, settings.Ids[index], token));
            var next = end < settings.Ids.Length ? settings.Scope + ":" + Number(end) : null;
            return new NativeRecordPage(records, next);
        }, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, [new KeyValuePair<string, object>(matchField, matchValue)], fields, limit,
            connection, cancellationToken);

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

    private static async Task<NativeRecord> ReadMessageAsync(HttpClient client, string id, CancellationToken token)
    {
        const string query = "query Message($id: bytea!) { message_view(where:{msg_id:{_eq:$id}},limit:2) { msg_id origin_domain_id destination_domain_id is_delivered origin_tx_hash destination_tx_hash send_occurred_at delivery_occurred_at } }";
        using var response = await client.PostAsJsonAsync(Endpoint, new { query, variables = new { id = "\\x" + id[2..] } }, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var root = document.RootElement;
        if (root.TryGetProperty("errors", out _))
            throw new InvalidDataException("Hyperlane Explorer rejected the exact message query.");
        var rows = root.GetProperty("data").GetProperty("message_view");
        if (rows.GetArrayLength() != 1 || ReadBytes(rows[0], "msg_id") != id)
            throw new InvalidDataException("Hyperlane Explorer returned a different message ID.");
        var row = rows[0];
        return new NativeRecord(Source, id, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["messageId"] = id,
            ["originDomainId"] = (long)row.GetProperty("origin_domain_id").GetUInt32(),
            ["destinationDomainId"] = (long)row.GetProperty("destination_domain_id").GetUInt32(),
            ["delivered"] = row.GetProperty("is_delivered").GetBoolean(),
            ["originTransaction"] = ReadBytes(row, "origin_tx_hash")!,
            ["destinationTransaction"] = ReadBytes(row, "destination_tx_hash")!,
            ["sentAtUnixSeconds"] = ReadTimestamp(row, "send_occurred_at")!,
            ["deliveredAtUnixSeconds"] = ReadTimestamp(row, "delivery_occurred_at")!,
            ["messageJson"] = row.GetRawText()
        });
    }

    private static string? ReadBytes(JsonElement row, string field)
    {
        var value = row.GetProperty(field).GetString()?.ToLowerInvariant();
        if (value == null)
            return null;
        if (value.Length is < 4 or > 258 || value.Length % 2 != 0 || !value.StartsWith("\\x", StringComparison.Ordinal) ||
            value.AsSpan(2).IndexOfAnyExcept("0123456789abcdef") >= 0)
            throw new InvalidDataException("Hyperlane Explorer returned malformed bytea metadata.");
        return "0x" + value[2..];
    }

    private static long? ReadTimestamp(JsonElement row, string field)
    {
        var value = row.GetProperty(field).GetString();
        if (value == null)
            return null;
        return DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).ToUnixTimeSeconds();
    }

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                MaxResponseContentBufferSize = 64 * 1024
            };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            return new OASISResult<T>(await read(settings, client, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Hyperlane Explorer message read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Hyperlane message could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide Hyperlane message IDs.");
        connection.RequireOnly("messageIds");
        var input = connection.Require("messageIds");
        if (input.Length > MaxMessages * 67)
            throw new ArgumentException("Supply up to 16 Hyperlane message IDs.");
        var ids = input.Split(',', StringSplitOptions.TrimEntries).Select(id => id.ToLowerInvariant()).ToArray();
        if (ids.Length > MaxMessages || ids.Any(id => !IsHex(id, 32)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new ArgumentException("Supply distinct comma-separated 32-byte Hyperlane message IDs.");
        Array.Sort(ids, StringComparer.Ordinal);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Endpoint.AbsoluteUri + "|" + string.Join(",", ids))));
        return new Settings(ids, scope);
    }

    private static bool IsHex(string value, int bytes) => value.Length == 2 + bytes * 2 &&
        value.StartsWith("0x", StringComparison.Ordinal) && value.AsSpan(2).IndexOfAnyExcept("0123456789abcdef") < 0;

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(string[] Ids, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length is < 66 or > 67 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Ids.Length)
                throw new ArgumentException("The Hyperlane cursor does not belong to this message selection.");
            return offset;
        }
    }
}
