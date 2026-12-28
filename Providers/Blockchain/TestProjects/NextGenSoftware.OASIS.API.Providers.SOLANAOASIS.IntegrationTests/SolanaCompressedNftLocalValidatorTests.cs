using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestHarnessSupport;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.IntegrationTests;

[TestClass]
public class SolanaCompressedNftLocalValidatorTests
{
    /// <summary>Run by .github/workflows/solana-compressed-nft.yml. Fails, never skips, without the validator.</summary>
    [TestMethod, TestCategory("CompressedNft")]
    public Task MintsTransfersAndBurnsOnARealBubblegumValidator() => CompressedNftRoundTrip.RunAsync();
}
