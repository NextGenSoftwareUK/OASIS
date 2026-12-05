#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Buffers.Binary;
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

namespace NextGenSoftware.OASIS.API.Providers.ENSOASIS;

/// <summary>Reads caller-selected names from a fixed finalized Ethereum ENS Registry snapshot.</summary>
public sealed class EnsNativeRegistryReader : INativeDataQueryProvider
{
    private const string Source = "registry-records";
    private const int MaxNames = 16;
    public ProviderType NativeDataProviderType => ProviderType.ENSOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var settings = Capture(connection);
        return settings.Endpoint.AbsoluteUri + "#" + Registry;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            var snapshot = await ReadSnapshotAsync(client, settings.Height, token);
            await ReadRecordAsync(client, snapshot, settings.Ids[0], token);
            return [new NativeDataSource(Source, "finalized ENS Registry owner, resolver and TTL data")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the ENS registry records source and a page size from 1 to 1000.");
            var snapshot = await ReadSnapshotAsync(client, settings.Height, token);
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Ids.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadRecordAsync(client, snapshot, settings.Ids[index], token));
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

    private const string Registry = "0x00000000000c2e074ec69a0dfb2997ba6c7d2e1e";
    private const string ZeroAddress = "0x0000000000000000000000000000000000000000";

    private static async Task<Snapshot> ReadSnapshotAsync(HttpClient client, long height, CancellationToken token)
    {
        if ((await RpcAsync(client, "eth_chainId", [], token)).GetString() != "0x1")
            throw new NativeConnectionRefusedException("Select an Ethereum mainnet RPC endpoint.");
        var finalized = await RpcAsync(client, "eth_getBlockByNumber", ["finalized", false], token);
        var number = finalized.GetProperty("number").GetString();
        if (number is not { Length: > 2 } || !number.StartsWith("0x", StringComparison.Ordinal) ||
            !long.TryParse(number.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var finalHeight) ||
            height > finalHeight)
            throw new NativeConnectionRefusedException("The ENS registry snapshot must be at a finalized block height.");
        var expected = "0x" + height.ToString("x", CultureInfo.InvariantCulture);
        var block = await RpcAsync(client, "eth_getBlockByNumber", [expected, false], token);
        var hash = block.GetProperty("hash").GetString();
        if (hash == null || !IsHex(hash, 66) || block.GetProperty("number").GetString() != expected)
            throw new InvalidDataException("The Ethereum RPC returned a different registry snapshot.");
        return new Snapshot(hash, height);
    }

    private static async Task<NativeRecord> ReadRecordAsync(HttpClient client, Snapshot snapshot, string name, CancellationToken token)
    {
        var node = Convert.ToHexString(EnsUniversalResolverCodec.Namehash(name)).ToLowerInvariant();
        var owner = Address(await CallAsync(client, snapshot, "0x02571be3" + node, 32, token));
        var resolver = Address(await CallAsync(client, snapshot, "0x0178b8bf" + node, 32, token));
        var ttlWord = await CallAsync(client, snapshot, "0x16a25cbd" + node, 32, token);
        if (ttlWord.AsSpan(0, 24).ContainsAnyExcept((byte)0))
            throw new InvalidDataException("The registry returned a noncanonical uint64 TTL.");
        var ttl = BinaryPrimitives.ReadUInt64BigEndian(ttlWord.AsSpan(24));
        if (owner == ZeroAddress && resolver == ZeroAddress && ttl == 0)
            throw new InvalidDataException("The requested name has no ENS Registry record at this snapshot.");
        return new NativeRecord(Source, name, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = name,
            ["node"] = "0x" + node,
            ["owner"] = owner,
            ["resolver"] = resolver,
            ["ttlSeconds"] = ttl.ToString(CultureInfo.InvariantCulture),
            ["blockHeight"] = snapshot.Height,
            ["blockHash"] = snapshot.Hash
        });
    }

    private static string Address(byte[] word)
    {
        if (word.AsSpan(0, 12).ContainsAnyExcept((byte)0))
            throw new InvalidDataException("The registry returned a noncanonical ABI address.");
        return "0x" + Convert.ToHexString(word.AsSpan(12)).ToLowerInvariant();
    }

    private static async Task<byte[]> CallAsync(HttpClient client, Snapshot snapshot, string data, int size, CancellationToken token)
    {
        var result = (await RpcAsync(client, "eth_call",
            [new { to = Registry, data }, new { blockHash = snapshot.Hash, requireCanonical = true }], token)).GetString();
        if (result == null || !IsHex(result, 2 + size * 2))
            throw new InvalidDataException("The Ethereum RPC returned malformed ENS Registry ABI values.");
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
            throw new InvalidDataException("The Ethereum RPC rejected the requested finalized ENS registry query.");
        return root.GetProperty("result").Clone();
    }

    private sealed record Snapshot(string Hash, long Height);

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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The ENS registry read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested ENS registry record could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide an Ethereum RPC, finalized block height and ENS names.");
        connection.RequireOnly("rpcUrl", "blockHeight", "names");
        if (!Uri.TryCreate(connection.Require("rpcUrl"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS Ethereum RPC endpoint.");
        if (!long.TryParse(connection.Require("blockHeight"), NumberStyles.None, CultureInfo.InvariantCulture, out var height) || height <= 0)
            throw new ArgumentException("Supply a positive finalized Ethereum block height.");
        var input = connection.Require("names");
        if (input.Length > MaxNames * 254)
            throw new ArgumentException("Supply up to 16 pre-normalized ASCII ENS names.");
        var names = input.Split(',', StringSplitOptions.TrimEntries);
        if (names.Length > MaxNames || names.Distinct(StringComparer.Ordinal).Count() != names.Length)
            throw new ArgumentException("Supply distinct pre-normalized ASCII ENS names.");
        foreach (var name in names)
            _ = EnsUniversalResolverCodec.DnsEncode(name);
        Array.Sort(names, StringComparer.Ordinal);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            endpoint.AbsoluteUri + "|" + Number(height) + "|" + string.Join(",", names))));
        return new Settings(endpoint, height, names, scope);
    }

    private static bool IsHex(string value, int length) => value.Length == length &&
        value.StartsWith("0x", StringComparison.Ordinal) && value.AsSpan(2).IndexOfAnyExcept("0123456789abcdef") < 0;

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, long Height, string[] Ids, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length is < 66 or > 67 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Ids.Length)
                throw new ArgumentException("The ENS cursor does not belong to this registry snapshot selection.");
            return offset;
        }
    }
}
