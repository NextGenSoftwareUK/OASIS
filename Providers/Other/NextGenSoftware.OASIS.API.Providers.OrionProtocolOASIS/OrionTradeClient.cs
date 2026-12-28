#nullable enable
using System;
using System.IO;
using System.Globalization;
using System.Numerics;
using System.Net.Http;
using System.Text.Json;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS;

namespace NextGenSoftware.OASIS.API.Providers.OrionProtocolOASIS;

/// <summary>Exact Ethereum Orion Exchange settlements observed by Blockscout.</summary>
internal sealed class OrionTradeClient(HttpClient client, string apiKey)
{
    public const string ContractAddress = "0xb5599f568d3f3e6113b286d010d2bca40a7745aa";
    private const string EventTopic = "0x2cb48e3cb1f0f27852a167ba54cb02d89bd8bf1beb99be6d42fa9d6535da5ad7";
    private const int MaximumResponseBytes = 512 * 1024;
    private static readonly Regex Hash = new(@"\A0x[0-9a-f]{64}\z", RegexOptions.CultureInvariant);

    public async Task VerifyFinalizedAsync(long block, CancellationToken token)
    {
        // Compare against the consensus finalized height before reading historical indexed logs.
        using var response = await client.PostAsJsonAsync("https://ethereum-rpc.publicnode.com/",
            new { jsonrpc = "2.0", id = 1, method = "eth_getBlockByNumber", @params = new object[] { "finalized", false } },
            token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var root = document.RootElement;
        var height = root.GetProperty("result").GetProperty("number").GetString();
        if (root.GetProperty("id").GetInt32() != 1 || height == null ||
            !height.StartsWith("0x", StringComparison.Ordinal) ||
            !long.TryParse(height.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var finalized) ||
            finalized < block)
            throw new InvalidDataException("The Orion trade block must be finalized on Ethereum.");
    }

    public sealed record Identity(string TransactionHash, string BlockHash, long BlockNumber, int LogIndex);

    public async Task<Trade> ReadAsync(Identity expected, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (!Hash.IsMatch(expected.TransactionHash) ||
            !Hash.IsMatch(expected.BlockHash) || expected.BlockNumber <= 0 || expected.LogIndex < 0)
            throw new ArgumentException("A canonical Orion Exchange settlement identity is required.", nameof(expected));

        var endpoint = new Uri(BlockscoutApi.BaseUrl(1) + "transactions/" + expected.TransactionHash + "/logs");
        BlockscoutApi.RequireKey(endpoint, apiKey);
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        request.Headers.Authorization = BlockscoutApi.Authorization(apiKey);
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.UserAgent.ParseAdd("OASIS-OrionRead/1.0");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        BlockscoutApi.EnsureAnswered(response);
        if (response.Content.Headers.ContentLength > MaximumResponseBytes)
            throw new InvalidDataException("Orion transaction logs exceed the response budget.");
        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var payload = new MemoryStream();
        var buffer = new byte[8192];
        int count;
        while ((count = await stream.ReadAsync(buffer.AsMemory(), cancellationToken)) != 0)
        {
            if (payload.Length + count > MaximumResponseBytes)
                throw new InvalidDataException("Orion transaction logs exceed the response budget.");
            payload.Write(buffer, 0, count);
        }

        payload.Position = 0;
        using var document = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 32 });
        var root = document.RootElement;
        if (root.GetProperty("next_page_params").ValueKind != JsonValueKind.Null)
            throw new InvalidDataException("The exact transaction log page must be complete within the response budget.");
        Trade? trade = null;
        foreach (var row in root.GetProperty("items").EnumerateArray())
        {
            if (row.GetProperty("index").GetInt32() != expected.LogIndex)
                continue;
            var topics = row.GetProperty("topics");
            if (trade != null ||
                !string.Equals(row.GetProperty("address").GetProperty("hash").GetString(), ContractAddress,
                    StringComparison.OrdinalIgnoreCase) ||
                row.GetProperty("transaction_hash").GetString() != expected.TransactionHash ||
                row.GetProperty("block_hash").GetString() != expected.BlockHash ||
                row.GetProperty("block_number").GetInt64() != expected.BlockNumber ||
                topics.GetArrayLength() != 4 || topics[0].GetString() != EventTopic ||
                topics[3].ValueKind != JsonValueKind.Null)
                throw new InvalidDataException("The indexed Orion trade differs from its configured identity.");

            var data = row.GetProperty("data").GetString();
            if (data == null || data.Length != 322 || !data.StartsWith("0x", StringComparison.Ordinal) ||
                data.AsSpan(2).IndexOfAnyExcept("0123456789abcdef") >= 0)
                throw new InvalidDataException("The Orion trade data is not five canonical ABI words.");
            trade = new Trade(Address(topics[1].GetString()), Address(topics[2].GetString()),
                Address("0x" + data.Substring(2, 64)), Address("0x" + data.Substring(66, 64)),
                Unsigned(data.AsSpan(130, 64), 48), Unsigned(data.AsSpan(194, 64), 16),
                Unsigned(data.AsSpan(258, 64), 16));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return trade ?? throw new InvalidDataException("Expected one exact indexed Orion Exchange trade.");
    }

    private static string Address(string? word)
    {
        if (word == null || !Hash.IsMatch(word) || word.AsSpan(2, 24).IndexOfAnyExcept('0') >= 0)
            throw new InvalidDataException("The Orion trade contains an invalid address word.");
        return "0x" + word[26..];
    }

    private static string Unsigned(ReadOnlySpan<char> word, int padding)
    {
        if (word[..padding].IndexOfAnyExcept('0') >= 0)
            throw new InvalidDataException("The Orion trade amount exceeds its ABI width.");
        // Keep large native units exact in JSON and virtual projections.
        return BigInteger.Parse("0" + word.ToString(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)
            .ToString(CultureInfo.InvariantCulture);
    }

    public sealed record Trade(string Buyer, string Seller, string BaseAsset, string QuoteAsset,
        string FilledPrice, string FilledAmount, string QuoteAmount);
}
