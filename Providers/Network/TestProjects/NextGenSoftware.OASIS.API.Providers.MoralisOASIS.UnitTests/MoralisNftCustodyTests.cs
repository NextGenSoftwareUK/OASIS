using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.MoralisOASIS.UnitTests;

/// <summary>Moralis has no minting or custody contract behind it: those calls are errors, not a result without a transaction.</summary>
[TestClass]
public sealed class MoralisNftCustodyTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task MintingAndCustodyAreRefused(bool activated)
    {
        using var api = new RecordingEndpoint("{\"version\":\"2.2\"}");
        var provider = new MoralisOASIS("test-api-key", api.Url) { IsProviderActivated = activated };
        var mint = new MintWeb3NFTRequest { Title = "test", SendToAddressAfterMinting = "receiver" };
        Assert.AreEqual("", UnsupportedTransferChecks.Problems("MoralisOASIS",
        [
            UnsupportedTransferChecks.Read("MintNFT", await provider.MintNFTAsync(mint)),
            UnsupportedTransferChecks.Read("MintNFT (sync)", provider.MintNFT(mint)),
            UnsupportedTransferChecks.Read("LockNFT", await provider.LockNFTAsync(new LockWeb3NFTRequest { NFTTokenAddress = "nft", Web3NFTId = Guid.NewGuid() })),
            UnsupportedTransferChecks.Read("UnlockNFT", await provider.UnlockNFTAsync(new UnlockWeb3NFTRequest { NFTTokenAddress = "nft", Web3NFTId = Guid.NewGuid() })),
            UnsupportedTransferChecks.Read("WithdrawNFT", await provider.WithdrawNFTAsync("nft", "1", "sender", UnsupportedTransferChecks.OwnerKey)),
            UnsupportedTransferChecks.Read("DepositNFT", await provider.DepositNFTAsync("nft", "1", "receiver", "source-transaction"))
        ], api.Requests.Count));
    }
}
