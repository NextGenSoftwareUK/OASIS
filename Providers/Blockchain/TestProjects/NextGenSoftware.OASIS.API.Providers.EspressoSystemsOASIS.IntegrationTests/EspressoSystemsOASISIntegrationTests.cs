using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.EspressoSystemsOASIS.IntegrationTests;

/// <summary>Real calls to the public Espresso mainnet query service (no key needed).</summary>
[TestClass]
public sealed class EspressoSystemsOASISIntegrationTests
{
    private static async Task<EspressoSystemsOASIS> ActivatedAsync()
    {
        var provider = new EspressoSystemsOASIS();
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        Assert.IsTrue(provider.IsProviderActivated);
        StringAssert.Contains(activated.Message, "block height");
        return provider;
    }

    [TestMethod]
    public async Task Activate_ReadsBlockHeight_ThenDeactivates()
    {
        var provider = await ActivatedAsync();
        var avatar = await provider.LoadAvatarByProviderKeyAsync("integration-node");
        Assert.IsFalse(avatar.IsError, avatar.Message);
        Assert.IsTrue(long.Parse(avatar.Result.MetaData["block_height"].ToString()) > 1_000_000);
        var deactivated = await provider.DeActivateProviderAsync();
        Assert.IsFalse(deactivated.IsError);
        Assert.IsFalse(provider.IsProviderActivated);
    }

    [TestMethod]
    public async Task LoadAllHolons_ReturnsTenConsecutiveRealBlocks()
    {
        var provider = await ActivatedAsync();
        var result = await provider.LoadAllHolonsAsync();
        Assert.IsFalse(result.IsError, result.Message);
        var heights = result.Result.Select(h => long.Parse(h.MetaData["height"].ToString())).ToList();
        Assert.AreEqual(10, heights.Count);
        CollectionAssert.AreEqual(Enumerable.Range(0, 10).Select(i => heights[0] + i).ToList(), heights);
        foreach (var block in result.Result)
            StringAssert.StartsWith(block.MetaData["hash"].ToString(), "BLOCK~");
    }

    [TestMethod]
    public async Task LoadHolon_ByHeight_ReturnsThatBlock_AndItsTransactions()
    {
        var provider = await ActivatedAsync();
        var block = await provider.LoadHolonAsync("1000000");
        Assert.IsFalse(block.IsError, block.Message);
        Assert.AreEqual("1000000", block.Result.MetaData["height"].ToString());
        StringAssert.StartsWith(block.Result.MetaData["hash"].ToString(), "BLOCK~");
        // Transactions are read per rollup namespace; mainnet block 25000000 has two in namespace 33139.
        var transactions = await provider.LoadHolonsForParentAsync("25000000:33139");
        Assert.IsFalse(transactions.IsError, transactions.Message);
        Assert.AreEqual(2, transactions.Result.Count());
        Assert.IsTrue((await provider.LoadHolonsForParentAsync("25000000")).IsError);
    }

    [TestMethod]
    public async Task LoadHolon_WithInvalidKey_IsAnError()
    {
        var provider = await ActivatedAsync();
        var result = await provider.LoadHolonAsync("not-a-height");
        Assert.IsTrue(result.IsError);
        Assert.IsNull(result.Result);
    }
}
