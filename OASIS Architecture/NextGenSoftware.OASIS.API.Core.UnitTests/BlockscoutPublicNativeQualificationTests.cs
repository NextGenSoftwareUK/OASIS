using System.Globalization;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>What an explorer address row must satisfy. The live read is in BlockscoutOASIS.IntegrationTests.</summary>
public class BlockscoutPublicNativeQualificationTests
{
    private static readonly string[] Addresses =
    {
        "0xc02aaa39b223fe8d0a0e5c4f27ead9083c756cc2",
        "0x6b175474e89094c44da98b954eedeac495271d0f",
        "0xa0b86991c6218b36c1d19d4a2e9eb0ce3606eb48"
    };

    private static void Validate(JsonElement row, string expected)
    {
        var hash = row.GetProperty("hash").GetString();
        Assert.NotNull(hash);
        Assert.Matches("^0x[0-9a-fA-F]{40}$", hash);
        Assert.Equal(expected, hash.ToLowerInvariant());
        Assert.True(row.GetProperty("is_contract").ValueKind is JsonValueKind.True or JsonValueKind.False);
        var balance = row.GetProperty("coin_balance");
        if (balance.ValueKind != JsonValueKind.Null)
        {
            string? text = balance.GetString();
            Assert.NotNull(text);
            Assert.Matches("^(0|[1-9][0-9]{0,77})$", text);
        }
        // An explorer can report an unindexed address with null balance. That
        // absence is not a zero balance or evidence of an indexed account.
    }

    [Theory]
    [InlineData("exact", true)] [InlineData("unindexed", true)]
    [InlineData("wrong-address", false)] [InlineData("numeric-balance", false)]
    [InlineData("noncanonical-balance", false)] [InlineData("missing-hash", false)]
    public void ExplorerObservationRequiresIdentityAndPreservesNullableExactBalance(string scenario, bool accepted)
    {
        var row = new Dictionary<string, object?>
        {
            ["hash"] = scenario == "wrong-address" ? Addresses[1] : Addresses[0],
            ["is_contract"] = true,
            ["coin_balance"] = scenario == "unindexed" ? null : scenario == "numeric-balance" ? 123 :
                scenario == "noncanonical-balance" ? "01" : "9007199254740993"
        };
        if (scenario == "missing-hash") row.Remove("hash");
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(row));
        if (accepted) Validate(document.RootElement, Addresses[0]);
        else Assert.NotNull(Record.Exception(() => Validate(document.RootElement, Addresses[0])));
    }
}
