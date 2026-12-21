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
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.deBridgeOASIS;

/// <summary>Reads exact native deBridge orders from the mainnet DLN tracking index.</summary>
public sealed class DeBridgeNativeOrderReader : INativeDataQueryProvider
{
    private const string Source = "orders";
    private const int MaxOrders = 16;
    private static readonly Uri Endpoint = new("https://stats-api.dln.trade/");
    public ProviderType NativeDataProviderType => ProviderType.deBridgeOASIS;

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
            await ReadOrderAsync(client, settings.Ids[0], token);
            return [new NativeDataSource(Source, "native deBridge DLN order tracking records")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the orders source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Ids.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadOrderAsync(client, settings.Ids[index], token));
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

    private static async Task<NativeRecord> ReadOrderAsync(HttpClient client, string id, CancellationToken token)
    {
        using var response = await client.GetAsync(new Uri(Endpoint, "api/Orders/" + id), token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var order = document.RootElement;
        if (!string.Equals(ReadWrapper(order, "orderId"), id, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The DLN index returned a different order identity.");

        var give = order.GetProperty("giveOfferWithMetadata");
        var take = order.GetProperty("takeOfferWithMetadata");
        var created = order.GetProperty("createdSrcEventMetadata");
        var state = order.GetProperty("state").GetString();
        if (string.IsNullOrWhiteSpace(state))
            throw new InvalidDataException("The DLN index omitted the order state.");
        var values = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["orderId"] = id,
            ["sourceChainId"] = ChainId(give),
            ["destinationChainId"] = ChainId(take),
            ["giveAmountAtomic"] = Amount(give),
            ["takeAmountAtomic"] = Amount(take),
            ["giveToken"] = ReadWrapper(give, "tokenAddress"),
            ["takeToken"] = ReadWrapper(take, "tokenAddress"),
            ["giveDecimals"] = (long)give.GetProperty("decimals").GetByte(),
            ["takeDecimals"] = (long)take.GetProperty("decimals").GetByte(),
            ["state"] = state,
            ["createdAtUnixSeconds"] = created.GetProperty("blockTimeStamp").GetInt64(),
            ["creationTransaction"] = ReadWrapper(created, "transactionHash"),
            ["orderJson"] = order.GetRawText()
        };
        return new NativeRecord(Source, id, values);
    }

    private static string ReadWrapper(JsonElement row, string field) =>
        row.GetProperty(field).GetProperty("stringValue").GetString() ??
        throw new InvalidDataException("The DLN index omitted a required order field.");

    private static long ChainId(JsonElement offer) =>
        long.TryParse(ReadWrapper(offer, "chainId"), NumberStyles.None, CultureInfo.InvariantCulture, out var chain) && chain > 0
            ? chain : throw new InvalidDataException("The DLN index returned an invalid chain ID.");

    private static string Amount(JsonElement offer)
    {
        var amount = ReadWrapper(offer, "amount");
        return amount is { Length: > 0 and <= 78 } && amount.All(char.IsAsciiDigit) ? amount :
            throw new InvalidDataException("The DLN index returned an invalid atomic token amount.");
    }

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                MaxResponseContentBufferSize = 512 * 1024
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The deBridge order read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested deBridge DLN order could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide deBridge DLN order IDs.");
        connection.RequireOnly("orderIds");
        var input = connection.Require("orderIds");
        if (input.Length > MaxOrders * 67)
            throw new ArgumentException("Supply up to 16 deBridge DLN order IDs.");
        var ids = input.Split(',', StringSplitOptions.TrimEntries).Select(id => id.ToLowerInvariant()).ToArray();
        if (ids.Length > MaxOrders || ids.Any(id => !IsHex(id, 32)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new ArgumentException("Supply distinct comma-separated 32-byte deBridge DLN order IDs.");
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
                throw new ArgumentException("The deBridge cursor does not belong to this order selection.");
            return offset;
        }
    }
}
