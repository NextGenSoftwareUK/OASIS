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
using static NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.EvmNativeLogReader;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

/// <summary>Reads exact finalized EVM blocks from reviewed public RPC operators.</summary>
public sealed class EvmNativeBlockMetadataReader : INativeDataQueryProvider
{
    private const string InkGenesis = "0x23a2658170ba70d014ba0d0d2709f8fbfe2fa660cd868c5f282f991eecbe38ee";
    private const string RitualGenesis = "0x220f7b8da21377ee959d6bf3dc6397ffb5ec0737c37b08974c08247d0822ba93";
    private readonly Network network;

    public EvmNativeBlockMetadataReader(ProviderType provider)
    {
        NativeDataProviderType = provider;
        network = provider switch
        {
            ProviderType.GelatoNetworkOASIS => new(new Uri("https://rpc-gel.inkonchain.com/"), "gelato-ink-finalized-blocks", 57073, InkGenesis, "Ink"),
            ProviderType.TenderlyOASIS => new(new Uri("https://rpc-ten.inkonchain.com/"), "tenderly-ink-finalized-blocks", 57073, InkGenesis, "Ink"),
            ProviderType.AnkrOASIS => new(new Uri("https://rpc.ankr.com/celo"), "ankr-celo-finalized-blocks", 42220,
                "0x19ea3339d3c8cda97235bc8293240d5b9dadcdfbb5d4b0b90ee731cac1bd11c3", "Celo"),
            ProviderType.RitualOASIS => new(new Uri("https://rpc.ritualfoundation.org/"), "ritual-finalized-blocks", 784, RitualGenesis, "Ritual"),
            _ => throw new ArgumentOutOfRangeException(nameof(provider))
        };
    }

    public ProviderType NativeDataProviderType { get; }

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        Capture(connection);
        return network.Endpoint.AbsoluteUri;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, reader, token) =>
        {
            var finalized = await VerifyNetworkAsync(reader, token);
            if (finalized < settings.Heights[0])
                throw new InvalidDataException("The selected block is beyond the finalized tip.");
            return [new NativeDataSource(network.Source, $"finalized {network.Name} block metadata")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (sourceName != network.Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the finalized block source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Heights.Length, start + pageSize);
            var finalized = await VerifyNetworkAsync(reader, token);
            if (settings.Heights[end - 1] > finalized)
                throw new InvalidDataException("The selected block is beyond the finalized tip.");

            var records = new List<NativeRecord>(end - start);
            foreach (var height in settings.Heights[start..end])
            {
                var block = await ReadBlockAsync(reader, height, token);
                var key = Number(height);
                records.Add(new NativeRecord(network.Source, key, new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["name"] = $"{network.Name} block {key}",
                    [network.Name + "ChainId"] = network.ChainId,
                    [network.Name + "BlockNumber"] = height,
                    [network.Name + "BlockHash"] = ReadHash(block.GetProperty("hash")),
                    [network.Name + "ParentHash"] = ReadHash(block.GetProperty("parentHash")),
                    [network.Name + "TimestampUnix"] = ReadQuantity(block.GetProperty("timestamp")),
                    [network.Name + "TransactionCount"] = (long)block.GetProperty("transactions").GetArrayLength()
                }));
            }
            var next = end < settings.Heights.Length ? settings.Scope + ":" + Number(end) : null;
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

    private async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var reader = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = network.Endpoint,
                MaxResponseContentBufferSize = 256 * 1024
            };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            return new OASISResult<T>(await read(settings, reader, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The finalized block read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested finalized block could not be read.");
        }
    }

    private async Task<long> VerifyNetworkAsync(HttpClient client, CancellationToken token)
    {
        if (ReadQuantity(await RpcAsync(client, "eth_chainId", [], token)) != network.ChainId)
            throw new InvalidDataException("The node is outside the reviewed chain.");
        var genesis = await ReadBlockAsync(client, 0, token);
        if (ReadHash(genesis.GetProperty("hash")) != network.GenesisHash)
            throw new InvalidDataException("The genesis hash differs from the reviewed chain.");
        var tip = await RpcAsync(client, "eth_getBlockByNumber", ["finalized", false], token);
        ReadHash(tip.GetProperty("hash"));
        return ReadQuantity(tip.GetProperty("number"));
    }

    private static async Task<JsonElement> ReadBlockAsync(HttpClient client, long height, CancellationToken token)
    {
        var block = await RpcAsync(client, "eth_getBlockByNumber", [Quantity(height), false], token);
        if (ReadQuantity(block.GetProperty("number")) != height)
            throw new InvalidDataException("The node returned a block outside the requested block height.");
        return block;
    }

    private Settings Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Provide exact positive finalized block heights.");
        connection.RequireOnly("heights");
        var raw = connection.Require("heights");
        if (raw.Length > 160)
            throw new NativeConnectionRefusedException("Provide up to eight positive block heights.");
        var entries = raw.Split(',', StringSplitOptions.TrimEntries);
        if (entries.Length is < 1 or > 8)
            throw new NativeConnectionRefusedException("Provide up to eight positive block heights.");
        var ids = new long[entries.Length];
        for (var index = 0; index < entries.Length; index++)
        {
            if (!long.TryParse(entries[index], NumberStyles.None, CultureInfo.InvariantCulture, out ids[index]) || ids[index] <= 0)
                throw new NativeConnectionRefusedException("Block heights must be positive decimal integers.");
        }
        if (ids.Distinct().Count() != ids.Length)
            throw new NativeConnectionRefusedException("Choose distinct block heights.");
        Array.Sort(ids);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            network.Source + ":" + string.Join(",", ids.Select(Number)))));
        return new Settings(ids, scope);
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Network(Uri Endpoint, string Source, long ChainId, string GenesisHash, string Name);

    private sealed record Settings(long[] Heights, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Heights.Length)
                throw new ArgumentException("The block cursor does not belong to this source selection.");
            return offset;
        }
    }
}
