#nullable enable

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO.Hashing;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.ThreeFoldOASIS;

/// <summary>A TFChain twin (pallet-tfgrid <c>Twin&lt;AccountId&gt;</c>).</summary>
public sealed record TfChainTwin(uint Id, byte[] AccountId, string? Relay, IReadOnlyList<TfChainEntityProof> Entities, byte[]? Pk)
{
    public string AccountIdHex => "0x" + Convert.ToHexString(AccountId).ToLowerInvariant();
}

public sealed record TfChainEntityProof(uint EntityId, byte[] Signature);

/// <summary>
/// Reads TFChain identities (twins) over Substrate JSON-RPC <c>state_getStorage</c>.
/// Storage layout and struct come from threefoldtech/tfchain substrate-node/pallets/pallet-tfgrid
/// (lib.rs: <c>Twins: StorageMap&lt;Blake2_128Concat, u32, Twin&gt;</c>,
/// <c>TwinIdByAccountID: StorageMap&lt;Blake2_128Concat, AccountId, u32&gt;</c>; types.rs: <c>Twin</c>).
/// </summary>
public sealed class TfChainTwinReader : IDisposable
{
    private readonly HttpClient _http;
    private readonly bool _ownsClient;
    private int _requestId;

    public TfChainTwinReader(string rpcUrl, HttpClient? http = null)
    {
        if (string.IsNullOrWhiteSpace(rpcUrl)) throw new ArgumentException("TFChain RPC URL is required.", nameof(rpcUrl));
        _ownsClient = http == null;
        _http = http ?? new NextGenSoftware.OASIS.Providers.Shared.ProviderHttpClient();
        RpcUrl = rpcUrl;
    }

    public string RpcUrl { get; }

    public async Task<OASISResult<TfChainTwin>> LoadTwinAsync(uint twinId, CancellationToken cancellationToken = default)
    {
        var result = new OASISResult<TfChainTwin>();
        try
        {
            byte[] idBytes = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(idBytes, twinId);
            byte[]? raw = await GetStorageAsync(StorageKey("TfgridModule", "Twins", idBytes), cancellationToken);
            if (raw == null)
            {
                result.IsError = true;
                result.Message = $"TFChain twin {twinId} not found.";
                return result;
            }
            result.Result = DecodeTwin(raw);
        }
        catch (Exception ex)
        {
            result.IsError = true;
            result.Message = "TFChain twin read failed: " + ex.Message;
            result.Exception = ex;
        }
        return result;
    }

    public async Task<OASISResult<TfChainTwin>> LoadTwinByAccountAsync(byte[] accountId, CancellationToken cancellationToken = default)
    {
        var result = new OASISResult<TfChainTwin>();
        try
        {
            if (accountId is not { Length: 32 }) throw new ArgumentException("A TFChain account id is 32 bytes.", nameof(accountId));
            byte[]? raw = await GetStorageAsync(StorageKey("TfgridModule", "TwinIdByAccountID", accountId), cancellationToken);
            if (raw == null)
            {
                result.IsError = true;
                result.Message = "No TFChain twin for account 0x" + Convert.ToHexString(accountId).ToLowerInvariant() + ".";
                return result;
            }
            return await LoadTwinAsync(BinaryPrimitives.ReadUInt32LittleEndian(raw), cancellationToken);
        }
        catch (Exception ex)
        {
            result.IsError = true;
            result.Message = "TFChain twin read failed: " + ex.Message;
            result.Exception = ex;
        }
        return result;
    }

    private async Task<byte[]?> GetStorageAsync(byte[] key, CancellationToken cancellationToken)
    {
        var request = new
        {
            jsonrpc = "2.0",
            id = Interlocked.Increment(ref _requestId),
            method = "state_getStorage",
            @params = new[] { "0x" + Convert.ToHexString(key).ToLowerInvariant() }
        };
        using HttpResponseMessage response = await _http.PostAsJsonAsync(RpcUrl, request, cancellationToken);
        response.EnsureSuccessStatusCode();
        using JsonDocument doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        if (doc.RootElement.TryGetProperty("error", out JsonElement error))
            throw new InvalidOperationException("TFChain RPC error: " + error.GetRawText());
        JsonElement value = doc.RootElement.GetProperty("result");
        if (value.ValueKind == JsonValueKind.Null) return null;
        string hex = value.GetString()!;
        return Convert.FromHexString(hex.StartsWith("0x", StringComparison.Ordinal) ? hex[2..] : hex);
    }

    public static byte[] StorageKey(string pallet, string item, byte[] mapKey)
    {
        byte[] key = new byte[16 + 16 + 16 + mapKey.Length];
        Twox128(Encoding.UTF8.GetBytes(pallet)).CopyTo(key, 0);
        Twox128(Encoding.UTF8.GetBytes(item)).CopyTo(key, 16);
        Blake2b.Hash(mapKey, 16).CopyTo(key, 32);
        mapKey.CopyTo(key, 48);
        return key;
    }

    public static byte[] Twox128(byte[] data)
    {
        byte[] output = new byte[16];
        BinaryPrimitives.WriteUInt64LittleEndian(output, XxHash64.HashToUInt64(data, 0));
        BinaryPrimitives.WriteUInt64LittleEndian(output.AsSpan(8), XxHash64.HashToUInt64(data, 1));
        return output;
    }

    public static TfChainTwin DecodeTwin(byte[] data)
    {
        var reader = new ScaleReader(data);
        uint id = reader.U32();
        byte[] account = reader.Bytes(32);
        byte[]? relay = reader.OptionVec();
        int entityCount = checked((int)reader.Compact());
        var entities = new List<TfChainEntityProof>(entityCount);
        for (int i = 0; i < entityCount; i++)
            entities.Add(new TfChainEntityProof(reader.U32(), reader.Vec()));
        byte[]? pk = reader.OptionVec();
        if (!reader.AtEnd) throw new FormatException("Unexpected trailing bytes in TFChain twin.");
        return new TfChainTwin(id, account, relay == null ? null : Encoding.UTF8.GetString(relay), entities, pk);
    }

    public void Dispose()
    {
        if (_ownsClient) _http.Dispose();
    }

    private ref struct ScaleReader
    {
        private readonly ReadOnlySpan<byte> _data;
        private int _pos;

        public ScaleReader(ReadOnlySpan<byte> data) { _data = data; _pos = 0; }

        public bool AtEnd => _pos == _data.Length;

        public byte[] Bytes(int count)
        {
            if (_pos + count > _data.Length) throw new FormatException("TFChain twin data is truncated.");
            byte[] value = _data.Slice(_pos, count).ToArray();
            _pos += count;
            return value;
        }

        public byte Byte() => Bytes(1)[0];

        public uint U32() => BinaryPrimitives.ReadUInt32LittleEndian(Bytes(4));

        public ulong Compact()
        {
            byte first = _data[_pos];
            switch (first & 3)
            {
                case 0: _pos += 1; return (ulong)(first >> 2);
                case 1: return (ulong)(BinaryPrimitives.ReadUInt16LittleEndian(Bytes(2)) >> 2);
                case 2: return U32() >> 2;
                default:
                    _pos += 1;
                    int length = (first >> 2) + 4;
                    if (length > 8) throw new FormatException("SCALE compact value too large.");
                    byte[] buffer = new byte[8];
                    Bytes(length).CopyTo(buffer, 0);
                    return BinaryPrimitives.ReadUInt64LittleEndian(buffer);
            }
        }

        public byte[] Vec() => Bytes(checked((int)Compact()));

        public byte[]? OptionVec() => Byte() switch
        {
            0 => null,
            1 => Vec(),
            _ => throw new FormatException("Invalid SCALE Option tag.")
        };
    }
}

/// <summary>BLAKE2b (RFC 7693), unkeyed, used for Substrate Blake2_128Concat storage hashers.</summary>
public static class Blake2b
{
    private static readonly ulong[] IV =
    {
        0x6a09e667f3bcc908UL, 0xbb67ae8584caa73bUL, 0x3c6ef372fe94f82bUL, 0xa54ff53a5f1d36f1UL,
        0x510e527fade682d1UL, 0x9b05688c2b3e6c1fUL, 0x1f83d9abfb41bd6bUL, 0x5be0cd19137e2179UL
    };

    private static readonly byte[,] Sigma =
    {
        { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 },
        { 14, 10, 4, 8, 9, 15, 13, 6, 1, 12, 0, 2, 11, 7, 5, 3 },
        { 11, 8, 12, 0, 5, 2, 15, 13, 10, 14, 3, 6, 7, 1, 9, 4 },
        { 7, 9, 3, 1, 13, 12, 11, 14, 2, 6, 5, 10, 4, 0, 15, 8 },
        { 9, 0, 5, 7, 2, 4, 10, 15, 14, 1, 11, 12, 6, 8, 3, 13 },
        { 2, 12, 6, 10, 0, 11, 8, 3, 4, 13, 7, 5, 15, 14, 1, 9 },
        { 12, 5, 1, 15, 14, 13, 4, 10, 0, 7, 6, 3, 9, 2, 8, 11 },
        { 13, 11, 7, 14, 12, 1, 3, 9, 5, 0, 15, 4, 8, 6, 2, 10 },
        { 6, 15, 14, 9, 11, 3, 0, 8, 12, 2, 13, 7, 1, 4, 10, 5 },
        { 10, 2, 8, 4, 7, 6, 1, 5, 15, 11, 9, 14, 3, 12, 13, 0 }
    };

    public static byte[] Hash(ReadOnlySpan<byte> data, int outputLength)
    {
        if (outputLength is < 1 or > 64) throw new ArgumentOutOfRangeException(nameof(outputLength));
        ulong[] h = (ulong[])IV.Clone();
        h[0] ^= 0x01010000UL ^ (ulong)outputLength;
        ulong[] m = new ulong[16];
        byte[] block = new byte[128];
        int offset = 0;
        ulong counter = 0;
        while (data.Length - offset > 128)
        {
            counter += 128;
            Compress(h, data.Slice(offset, 128), m, counter, false);
            offset += 128;
        }
        int remaining = data.Length - offset;
        data.Slice(offset, remaining).CopyTo(block);
        counter += (ulong)remaining;
        Compress(h, block, m, counter, true);

        byte[] full = new byte[64];
        for (int i = 0; i < 8; i++) BinaryPrimitives.WriteUInt64LittleEndian(full.AsSpan(i * 8), h[i]);
        return full.AsSpan(0, outputLength).ToArray();
    }

    private static void Compress(ulong[] h, ReadOnlySpan<byte> block, ulong[] m, ulong counter, bool last)
    {
        for (int i = 0; i < 16; i++) m[i] = BinaryPrimitives.ReadUInt64LittleEndian(block.Slice(i * 8, 8));
        Span<ulong> v = stackalloc ulong[16];
        for (int i = 0; i < 8; i++) { v[i] = h[i]; v[i + 8] = IV[i]; }
        v[12] ^= counter;
        if (last) v[14] = ~v[14];
        for (int r = 0; r < 12; r++)
        {
            int s = r % 10;
            G(v, 0, 4, 8, 12, m[Sigma[s, 0]], m[Sigma[s, 1]]);
            G(v, 1, 5, 9, 13, m[Sigma[s, 2]], m[Sigma[s, 3]]);
            G(v, 2, 6, 10, 14, m[Sigma[s, 4]], m[Sigma[s, 5]]);
            G(v, 3, 7, 11, 15, m[Sigma[s, 6]], m[Sigma[s, 7]]);
            G(v, 0, 5, 10, 15, m[Sigma[s, 8]], m[Sigma[s, 9]]);
            G(v, 1, 6, 11, 12, m[Sigma[s, 10]], m[Sigma[s, 11]]);
            G(v, 2, 7, 8, 13, m[Sigma[s, 12]], m[Sigma[s, 13]]);
            G(v, 3, 4, 9, 14, m[Sigma[s, 14]], m[Sigma[s, 15]]);
        }
        for (int i = 0; i < 8; i++) h[i] ^= v[i] ^ v[i + 8];
    }

    private static void G(Span<ulong> v, int a, int b, int c, int d, ulong x, ulong y)
    {
        v[a] = v[a] + v[b] + x; v[d] = ulong.RotateRight(v[d] ^ v[a], 32);
        v[c] = v[c] + v[d]; v[b] = ulong.RotateRight(v[b] ^ v[c], 24);
        v[a] = v[a] + v[b] + y; v[d] = ulong.RotateRight(v[d] ^ v[a], 16);
        v[c] = v[c] + v[d]; v[b] = ulong.RotateRight(v[b] ^ v[c], 63);
    }
}
