using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Common;
using Provider = NextGenSoftware.OASIS.API.Providers.MoralisOASIS.MoralisOASIS;

namespace NextGenSoftware.OASIS.API.Providers.MoralisOASIS.UnitTests;

[TestClass]
public sealed class MoralisBurnCapabilityTests
{
    // Burn is a real ERC-721 write: it must reject unusable input before any activation, RPC call or signing.
    [TestMethod]
    public async Task AsyncBurnRejectsAMissingRequestWithoutActivating()
    {
        var provider = new ActivationProbe();

        var result = await provider.BurnNFTAsync(null!);

        Assert.IsTrue(result.IsError);
        StringAssert.Contains(result.Message, "NFTTokenAddress and a numeric TokenId are required.");
        Assert.IsNull(result.Result);
        Assert.AreEqual(0, provider.ActivationAttempts);
        Assert.IsFalse(provider.IsProviderActivated);
    }

    [TestMethod]
    public void SyncBurnRejectsAMissingRequestWithoutActivating()
    {
        var provider = new ActivationProbe();

        var result = provider.BurnNFT(null!);

        Assert.IsTrue(result.IsError);
        StringAssert.Contains(result.Message, "NFTTokenAddress and a numeric TokenId are required.");
        Assert.IsNull(result.Result);
        Assert.AreEqual(0, provider.ActivationAttempts);
    }

    private sealed class ActivationProbe : Provider
    {
        public ActivationProbe() : base("offline-capability-test") { }

        public int ActivationAttempts { get; private set; }

        public override Task<OASISResult<bool>> ActivateProviderAsync()
        {
            ActivationAttempts++;
            throw new InvalidOperationException("Unsupported burns must not activate a provider.");
        }
    }
}
