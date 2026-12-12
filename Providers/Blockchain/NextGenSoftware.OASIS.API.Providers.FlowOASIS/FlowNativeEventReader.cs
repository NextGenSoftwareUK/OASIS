#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.FlowOASIS;

/// <summary>Reads sealed Flow events and exposes typed Cadence scalars from their native payload.</summary>
public sealed class FlowNativeEventReader : INativeDataQueryProvider
{
    private const int MaxEvents = 5000;
    private static readonly Regex EventTypePattern = new(
        @"\A(?:flow\.[A-Za-z_][A-Za-z0-9_]*|A\.[A-Fa-f0-9]{16}\.[A-Za-z_][A-Za-z0-9_]*\.[A-Za-z_][A-Za-z0-9_]*)\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    public ProviderType NativeDataProviderType => ProviderType.FlowOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var settings = Capture(connection);
        return settings.Chain + ":" + settings.EventType;
    }

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, (settings, _, _) =>
            Task.FromResult<IReadOnlyList<NativeDataSource>>([new NativeDataSource(settings.EventType, "sealed Flow events")]),
            cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != settings.EventType || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the requested Flow event type and a page size from 1 to 1000.");
            var offset = settings.ReadOffset(continuationToken);
            var data = await GetAsync(client, "events?type=" + Uri.EscapeDataString(settings.EventType) +
                "&start_height=" + Number(settings.From) + "&end_height=" + Number(settings.To), token);
            var items = ReadEvents(data, settings, token);
            if (offset > 0 && offset >= items.Count)
                throw new ArgumentException("The Flow offset exceeds this event selection.");
            var ordered = items.OrderBy(item => item.Height).ThenBy(item => item.Transaction).ThenBy(item => item.Index);
            var page = ordered.Skip(offset).Take(pageSize).Select(item => item.Record).ToArray();
            var next = offset + page.Length;
            return new NativeRecordPage(page, next < items.Count ? settings.Scope + ":" + Number(next) : null);
        }, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, [new KeyValuePair<string, object>(matchField, matchValue)],
            fields, limit, connection, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
        IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        try
        {
            return QueryNativePredicateRecordsAsync(sourceName, NativeRecordFilter.CaptureEqualities(matches), fields, limit,
                connection, cancellationToken);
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

    private static List<(long Height, long Transaction, long Index, NativeRecord Record)> ReadEvents(JsonElement blocks,
        Settings settings, CancellationToken token)
    {
        var records = new List<(long, long, long, NativeRecord)>();
        var seen = new HashSet<(long, long, long)>();
        foreach (var block in blocks.EnumerateArray())
        {
            var height = ParseNumber(block.GetProperty("block_height").GetString());
            if (height < settings.From || height > settings.To)
                throw new InvalidDataException("The Flow node returned an out-of-range event block.");
            var blockId = Hash(block.GetProperty("block_id"));
            var timestamp = block.GetProperty("block_timestamp").GetDateTimeOffset();
            foreach (var item in block.GetProperty("events").EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                var tx = ParseNumber(item.GetProperty("transaction_index").GetString());
                var index = ParseNumber(item.GetProperty("event_index").GetString());
                if (records.Count == MaxEvents || !seen.Add((height, tx, index)) ||
                    item.GetProperty("type").GetString() != settings.EventType)
                    throw new InvalidDataException("The Flow node returned too many, duplicate or unexpected events.");

                var id = Hash(item.GetProperty("transaction_id"));
                using var payload = JsonDocument.Parse(Convert.FromBase64String(item.GetProperty("payload").GetString()!));
                var eventValue = payload.RootElement.GetProperty("value");
                if (payload.RootElement.GetProperty("type").GetString() != "Event" ||
                    eventValue.GetProperty("id").GetString() != settings.EventType)
                    throw new InvalidDataException("The Cadence payload has a different event type.");

                var fields = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["blockHeight"] = height, ["blockId"] = blockId, ["blockTimestamp"] = timestamp,
                    ["transactionId"] = id, ["transactionIndex"] = tx, ["eventIndex"] = index,
                    ["cadencePayloadJson"] = payload.RootElement.GetRawText()
                };
                foreach (var field in eventValue.GetProperty("fields").EnumerateArray())
                    fields.Add("cadence." + field.GetProperty("name").GetString(), CadenceValue(field.GetProperty("value")));
                records.Add((height, tx, index, new NativeRecord(settings.EventType, id + ":" + Number(index), fields)));
            }
        }
        return records;
    }

    private static object CadenceValue(JsonElement field)
    {
        var type = field.GetProperty("type").GetString() ?? throw new InvalidDataException();
        var value = field.GetProperty("value");
        if (type == "Optional")
            return value.ValueKind == JsonValueKind.Null ? null! : CadenceValue(value);
        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            return value.GetBoolean();
        if (value.ValueKind != JsonValueKind.String)
            return value.GetRawText();
        var text = value.GetString()!;
        if (type.StartsWith("Int", StringComparison.Ordinal) || type.StartsWith("UInt", StringComparison.Ordinal) ||
            type.StartsWith("Word", StringComparison.Ordinal))
            return long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var integer) ? integer : text;
        if (type is "Fix64" or "UFix64")
            return decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var fixedPoint) ? fixedPoint : text;
        return text;
    }

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = settings.Endpoint,
                MaxResponseContentBufferSize = 8 * 1024 * 1024
            };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            var network = await GetAsync(client, "network/parameters", token);
            if (network.GetProperty("chain_id").GetString() != settings.Chain)
                throw new NativeConnectionRefusedException("The Flow Access node reported a different chain ID.");
            var head = await GetAsync(client, "blocks?height=sealed", token);
            if (head.GetArrayLength() != 1 || ParseNumber(head[0].GetProperty("header").GetProperty("height").GetString()) < settings.To)
                throw new NativeConnectionRefusedException("The Flow event range must be fully sealed.");
            return new OASISResult<T>(await read(settings, client, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Flow event read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or FormatException or InvalidOperationException
            or HttpRequestException or JsonException or InvalidDataException or IOException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested sealed Flow events could not be read.");
        }
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, string path, CancellationToken token)
    {
        using var response = await client.GetAsync(path, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        return document.RootElement.Clone();
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide the Flow Access endpoint, chain ID, event type and sealed block range.");
        connection.RequireOnly("endpoint", "chainId", "eventType", "fromBlock", "toBlock");
        if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide a trusted HTTPS Flow Access endpoint.");
        var chain = connection.Require("chainId");
        if (chain is not ("flow-mainnet" or "flow-testnet" or "flow-emulator"))
            throw new NativeConnectionRefusedException("Select a supported Flow chain ID.");

        var eventType = connection.Require("eventType");
        if (eventType.Length > 200 || !EventTypePattern.IsMatch(eventType))
            throw new ArgumentException("Supply a qualified Flow event type.");
        var from = ParseNumber(connection.Require("fromBlock"));
        var to = ParseNumber(connection.Require("toBlock"));
        if (to < from || to - from >= 32)
            throw new ArgumentException("Supply a range of up to 32 sealed Flow blocks.");

        var root = endpoint.AbsoluteUri.TrimEnd('/');
        if (!endpoint.AbsolutePath.TrimEnd('/').EndsWith("/v1", StringComparison.Ordinal))
            root += "/v1";
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(chain + "|" + eventType + "|" + Number(from) + "|" + Number(to))));
        return new Settings(new Uri(root + "/"), chain, eventType, from, to, scope);
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static long ParseNumber(string? value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number :
            throw new InvalidDataException("Expected a nonnegative Flow block height or index.");

    private static string Hash(JsonElement value)
    {
        var text = value.GetString();
        if (text is not { Length: 64 } || !text.All(Uri.IsHexDigit))
            throw new InvalidDataException("The Flow node returned an invalid identifier.");
        return text.ToLowerInvariant();
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Chain, string EventType, long From, long To, string Scope)
    {
        internal int ReadOffset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length is < 66 or > 69 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset is < 1 or >= MaxEvents)
                throw new ArgumentException("The cursor does not belong to this Flow event selection.");
            return offset;
        }
    }
}
