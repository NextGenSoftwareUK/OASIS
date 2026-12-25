using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Compression;

public sealed record DasAsset(string Id, bool Compressed, string Name, string Symbol, string JsonUri, string Owner,
    string MerkleTree, ulong LeafIndex, uint SellerFeeBasisPoints)
{
    public bool Burnt { get; init; }
    public string DataHash { get; init; }
    public string CreatorHash { get; init; }
    public string AssetDataHash { get; init; }
    public byte? Flags { get; init; }
    public string CoreCollection { get; init; }
}

public sealed record DasProof(string Root, string[] Proof, ulong NodeIndex, string TreeId);

/// <summary>getAsset of the Metaplex Digital Asset Standard API.</summary>
public sealed class DasClient(HttpClient http, string url)
{
    public async Task<DasAsset> GetAssetAsync(string assetId)
    {
        // The URL can hold an API key: failures must not repeat it.
        using var response = await http.PostAsJsonAsync(url, new { jsonrpc = "2.0", id = "oasis", method = "getAsset", @params = new { id = assetId } });
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"The DAS RPC answered {(int)response.StatusCode} for getAsset.");
        return Parse(await response.Content.ReadAsStringAsync());
    }

    public async Task<DasProof> GetAssetProofAsync(string assetId)
    {
        using var response = await http.PostAsJsonAsync(url, new { jsonrpc = "2.0", id = "oasis", method = "getAssetProof", @params = new { id = assetId } });
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"The DAS RPC answered {(int)response.StatusCode} for getAssetProof.");
        return ParseProof(await response.Content.ReadAsStringAsync());
    }

    public static DasProof ParseProof(string body)
    {
        using var json = JsonDocument.Parse(body);
        if (json.RootElement.TryGetProperty("error", out var error))
            throw new InvalidOperationException($"The DAS RPC refused getAssetProof: {(error.TryGetProperty("message", out var message) ? message.GetString() : "no message")}");
        var proof = json.RootElement.GetProperty("result");
        return new DasProof(proof.GetProperty("root").GetString(),
            proof.GetProperty("proof").EnumerateArray().Select(node => node.GetString()).ToArray(),
            proof.GetProperty("node_index").GetUInt64(), proof.GetProperty("tree_id").GetString());
    }

    public static DasAsset Parse(string body)
    {
        using var json = JsonDocument.Parse(body);
        if (json.RootElement.TryGetProperty("error", out var error))
            throw new InvalidOperationException($"The DAS RPC refused getAsset: {(error.TryGetProperty("message", out var message) ? message.GetString() : "no message")}");
        var asset = json.RootElement.GetProperty("result");
        var content = asset.GetProperty("content");
        var metadata = content.GetProperty("metadata");
        var compression = asset.GetProperty("compression");
        return new DasAsset(
            asset.GetProperty("id").GetString(),
            compression.GetProperty("compressed").GetBoolean(),
            Text(metadata, "name"), Text(metadata, "symbol"), Text(content, "json_uri"),
            asset.GetProperty("ownership").GetProperty("owner").GetString(),
            Text(compression, "tree"),
            compression.TryGetProperty("leaf_id", out var leaf) && leaf.ValueKind == JsonValueKind.Number ? leaf.GetUInt64() : 0,
            asset.TryGetProperty("royalty", out var royalty) && royalty.TryGetProperty("basis_points", out var points) ? points.GetUInt32() : 0)
        {
            Burnt = asset.TryGetProperty("burnt", out var burnt) && burnt.ValueKind == JsonValueKind.True,
            DataHash = Text(compression, "data_hash"),
            CreatorHash = Text(compression, "creator_hash"),
            AssetDataHash = Text(compression, "asset_data_hash"),
            Flags = compression.TryGetProperty("flags", out var flags) && flags.ValueKind == JsonValueKind.Number ? flags.GetByte() : null,
            CoreCollection = asset.TryGetProperty("grouping", out var groups) && groups.ValueKind == JsonValueKind.Array
                ? groups.EnumerateArray().Where(g => Text(g, "group_key") == "collection").Select(g => Text(g, "group_value")).FirstOrDefault()
                : null
        };
    }

    private static string Text(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
