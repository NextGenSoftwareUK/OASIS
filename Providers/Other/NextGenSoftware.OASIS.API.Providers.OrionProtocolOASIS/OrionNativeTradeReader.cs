#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.OrionProtocolOASIS;

/// <summary>Reads caller-selected Orion Exchange settlement events from Ethereum transaction logs.</summary>
public sealed class OrionNativeTradeReader : INativeDataQueryProvider
{
    private const string Source = "orion-ethereum-trades";
    private const int MaxEvents = 8;
    // Source identity only: it feeds imported holon ids and saved mappings, so it must not follow the API host.
    private static readonly Uri Endpoint = new("https://eth.blockscout.com");
    public ProviderType NativeDataProviderType => ProviderType.OrionProtocolOASIS;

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
            await client.VerifyFinalizedAsync(settings.Events[^1].BlockNumber, token);
            await client.ReadAsync(settings.Events[0], token);
            return [new NativeDataSource(Source, "historical Orion Exchange trades")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Orion trades source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Events.Length, start + Math.Min(pageSize, 4));
            await client.VerifyFinalizedAsync(settings.Events[^1].BlockNumber, token);
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadEventAsync(client, settings.Events[index], token));
            var next = end < settings.Events.Length ? settings.Scope + ":" + Number(end) : null;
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

    private static async Task<NativeRecord> ReadEventAsync(OrionTradeClient client,
        OrionTradeClient.Identity expected, CancellationToken token)
    {
        var trade = await client.ReadAsync(expected, token);
        var key = expected.TransactionHash + ":" + Number(expected.LogIndex);
        return new NativeRecord(Source, key, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = key,
            ["OrionChainId"] = 1L,
            ["OrionExchange"] = OrionTradeClient.ContractAddress,
            ["OrionTransactionHash"] = expected.TransactionHash,
            ["OrionBlockHash"] = expected.BlockHash,
            ["OrionBlockNumber"] = expected.BlockNumber,
            ["OrionLogIndex"] = (long)expected.LogIndex,
            ["OrionBuyer"] = trade.Buyer,
            ["OrionSeller"] = trade.Seller,
            ["OrionBaseAsset"] = trade.BaseAsset,
            ["OrionQuoteAsset"] = trade.QuoteAsset,
            ["OrionFilledPriceRaw"] = trade.FilledPrice,
            ["OrionFilledAmountRaw"] = trade.FilledAmount,
            ["OrionQuoteAmountRaw"] = trade.QuoteAmount
        });
    }

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, OrionTradeClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                MaxResponseContentBufferSize = 256 * 1024
            };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            var tradeClient = new OrionTradeClient(client, connection!.Optional("apiKey"));
            return new OASISResult<T>(await read(settings, tradeClient, token)) { IsLoaded = true };
        }
        catch (BlockscoutRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", BlockscoutApi.CallerMessage(error));
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Orion trade read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested historical Orion Exchange trade could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Provide exact historical Orion Exchange trade identities.");
        connection.RequireOnly("events", "apiKey");
        var raw = connection.Require("events");
        if (raw.Length > 4096)
            throw new NativeConnectionRefusedException("Supply up to eight Orion trade identities.");

        try
        {
            using var doc = JsonDocument.Parse(raw, new JsonDocumentOptions { MaxDepth = 4 });
            var source = doc.RootElement;
            if (source.ValueKind != JsonValueKind.Array || source.GetArrayLength() is < 1 or > MaxEvents)
                throw new NativeConnectionRefusedException("Supply a JSON array of one to eight Orion trades.");
            var events = source.EnumerateArray().Select(ReadIdentity).OrderBy(entry => entry.BlockNumber).ThenBy(entry => entry.LogIndex).ToArray();
            if (events.Select(entry => (entry.BlockNumber, entry.LogIndex)).Distinct().Count() != events.Length)
                throw new NativeConnectionRefusedException("Choose distinct Orion block and log identities.");
            var scope = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(events)));
            return new Settings(events, scope);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or FormatException ||
            error is InvalidOperationException and not NativeConnectionRefusedException)
        {
            throw new NativeConnectionRefusedException("Each Orion trade needs a transaction hash, block hash, block number and log index.");
        }
    }

    private static OrionTradeClient.Identity ReadIdentity(JsonElement record)
    {
        if (record.EnumerateObject().Count() != 4)
            throw new NativeConnectionRefusedException("Each Orion trade must contain the four identity fields.");
        var block = record.GetProperty("blockNumber").GetInt64();
        var index = record.GetProperty("logIndex").GetInt32();
        if (block <= 0 || index < 0)
            throw new NativeConnectionRefusedException("Orion block numbers must be positive and log indices nonnegative.");
        return new OrionTradeClient.Identity(ReadHash(record, "transactionHash"),
            ReadHash(record, "blockHash"), block, index);
    }

    private static string ReadHash(JsonElement record, string property)
    {
        var value = record.GetProperty(property).GetString()?.ToLowerInvariant();
        return value is not null && IsHex(value, 32)
            ? value : throw new NativeConnectionRefusedException("Orion transaction and block hashes must be 32-byte hexadecimal strings.");
    }

    private static bool IsHex(string value, int bytes) => value.Length == 2 + bytes * 2 &&
        value.StartsWith("0x", StringComparison.Ordinal) && value.AsSpan(2).IndexOfAnyExcept("0123456789abcdef") < 0;

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(OrionTradeClient.Identity[] Events, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length is < 66 or > 67 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Events.Length)
                throw new ArgumentException("The Orion trade cursor does not belong to this trade selection.");
            return offset;
        }
    }
}
