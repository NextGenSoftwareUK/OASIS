#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Numerics;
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

namespace NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS;

/// <summary>Reads exact historic Chainlink AggregatorV3 rounds at a finalized Ethereum block.</summary>
public sealed class ChainLinkNativeRoundReader : INativeDataQueryProvider
{
    private const string Source = "aggregator-rounds";
    private const int MaxRounds = 16;
    public ProviderType NativeDataProviderType => ProviderType.ChainLinkOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var settings = Capture(connection);
        return settings.Endpoint.AbsoluteUri + "#" + settings.Feed;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            var snapshot = await ReadSnapshotAsync(client, settings.Feed, token);
            await ReadRoundAsync(client, snapshot, settings.Ids[0], token);
            return [new NativeDataSource(Source, "finalized Chainlink AggregatorV3 rounds")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the oracle rounds source and a page size from 1 to 1000.");
            var snapshot = await ReadSnapshotAsync(client, settings.Feed, token);
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Ids.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadRoundAsync(client, snapshot, settings.Ids[index], token));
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

    private static async Task<Snapshot> ReadSnapshotAsync(HttpClient client, string feed, CancellationToken token)
    {
        if ((await RpcAsync(client, "eth_chainId", [], token)).GetString() != "0x1")
            throw new NativeConnectionRefusedException("Select an Ethereum mainnet RPC endpoint.");
        var block = await RpcAsync(client, "eth_getBlockByNumber", ["finalized", false], token);
        var hash = block.GetProperty("hash").GetString();
        if (hash == null || !IsHex(hash, 66))
            throw new InvalidDataException("The Ethereum RPC returned an invalid finalized block hash.");
        var snapshot = new Snapshot(feed, hash, 0);
        var decimalsBytes = await CallAsync(client, snapshot, "0x313ce567", 32, token);
        var decimals = new BigInteger(decimalsBytes, isUnsigned: true, isBigEndian: true);
        if (decimals > byte.MaxValue)
            throw new InvalidDataException("The feed decimals are outside the AggregatorV3 range.");
        return snapshot with { Decimals = (byte)decimals };
    }

    private static async Task<NativeRecord> ReadRoundAsync(HttpClient client, Snapshot snapshot, BigInteger roundId, CancellationToken token)
    {
        var argument = Convert.ToHexString(roundId.ToByteArray(isUnsigned: true, isBigEndian: true)).ToLowerInvariant().PadLeft(64, '0');
        var bytes = await CallAsync(client, snapshot, "0x9a6fc8f5" + argument, 160, token);
        var returnedRound = Word(bytes, 0);
        var started = Word(bytes, 2);
        var updated = Word(bytes, 3);
        var answeredInRound = Word(bytes, 4);
        if (returnedRound != roundId || started <= 0 || updated < started || updated > long.MaxValue ||
            answeredInRound <= 0 || answeredInRound >= MaxRoundIdExclusive)
            throw new InvalidDataException("The feed did not return a completed observation for the exact round.");
        var round = Format(roundId);
        return new NativeRecord(Source, snapshot.Feed + ":" + round, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["feed"] = snapshot.Feed,
            ["roundId"] = round,
            ["answerAtomic"] = Format(Word(bytes, 1, signed: true)),
            ["decimals"] = (long)snapshot.Decimals,
            ["startedAtUnixSeconds"] = (long)started,
            ["updatedAtUnixSeconds"] = (long)updated,
            ["answeredInRound"] = Format(answeredInRound),
            ["observationBlockHash"] = snapshot.Hash
        });
    }

    private static BigInteger Word(byte[] bytes, int index, bool signed = false) =>
        new(bytes.AsSpan(index * 32, 32), isUnsigned: !signed, isBigEndian: true);

    private static async Task<byte[]> CallAsync(HttpClient client, Snapshot snapshot, string data, int size, CancellationToken token)
    {
        var result = (await RpcAsync(client, "eth_call",
            [new { to = snapshot.Feed, data }, new { blockHash = snapshot.Hash, requireCanonical = true }], token)).GetString();
        if (result == null || !IsHex(result, 2 + size * 2))
            throw new InvalidDataException("The Ethereum RPC returned malformed AggregatorV3 ABI values.");
        return Convert.FromHexString(result.AsSpan(2));
    }

    private static async Task<JsonElement> RpcAsync(HttpClient client, string method, object[] args, CancellationToken token)
    {
        using var response = await client.PostAsJsonAsync(client.BaseAddress,
            new { jsonrpc = "2.0", id = 1, method, @params = args }, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var root = document.RootElement;
        if (root.TryGetProperty("error", out _) || root.GetProperty("id").GetInt32() != 1)
            throw new InvalidDataException("The Ethereum RPC rejected the requested finalized feed query.");
        return root.GetProperty("result").Clone();
    }

    private static string Format(BigInteger value) => value.ToString(CultureInfo.InvariantCulture);

    private sealed record Snapshot(string Feed, string Hash, byte Decimals);

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = settings.Endpoint,
                MaxResponseContentBufferSize = 128 * 1024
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Chainlink oracle read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Chainlink oracle round could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide an Ethereum RPC endpoint, Chainlink feed address and round IDs.");
        connection.RequireOnly("rpcUrl", "feed", "roundIds");
        if (!Uri.TryCreate(connection.Require("rpcUrl"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS Ethereum RPC endpoint.");
        var feed = connection.Require("feed").ToLowerInvariant();
        if (!IsHex(feed, 42))
            throw new ArgumentException("Supply a 20-byte Chainlink feed address.");
        var input = connection.Require("roundIds");
        if (input.Length > MaxRounds * 26)
            throw new ArgumentException("Supply up to 16 Chainlink round IDs.");
        var parts = input.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length > MaxRounds)
            throw new ArgumentException("Supply up to 16 Chainlink round IDs.");
        var ids = parts.Select(part => BigInteger.Parse(part, NumberStyles.None, CultureInfo.InvariantCulture)).ToArray();
        if (ids.Any(id => id <= 0 || id >= MaxRoundIdExclusive) || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("Supply distinct positive uint80 Chainlink round IDs.");
        Array.Sort(ids);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            endpoint.AbsoluteUri + "|" + feed + "|" + string.Join(",", ids.Select(Format)))));
        return new Settings(endpoint, feed, ids, scope);
    }

    private static readonly BigInteger MaxRoundIdExclusive = BigInteger.One << 80;

    private static bool IsHex(string value, int length) => value.Length == length &&
        value.StartsWith("0x", StringComparison.Ordinal) && value.AsSpan(2).IndexOfAnyExcept("0123456789abcdef") < 0;

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Feed, BigInteger[] Ids, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length is < 66 or > 67 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Ids.Length)
                throw new ArgumentException("The Chainlink cursor does not belong to this oracle round selection.");
            return offset;
        }
    }
}
