using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Providers.TestSupport;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.BlockStackOASIS.UnitTests;

/// <summary>
/// OASIS signs no Stacks transfer, so nothing that moves tokens or NFTs may report success. Calls that would have reached the
/// public Stacks API run on a provider that is not activated: these tests never touch a public network.
/// </summary>
public class BlockStackTransferTests
{
    [Fact]
    public async Task TokenAndBridgeTransfersAreRefused()
    {
        IOASISBlockchainStorageProvider provider = new BlockStackOASIS();
        var outcomes = await UnsupportedTransferChecks.TokenCalls(provider);
        outcomes.AddRange(await UnsupportedTransferChecks.BridgeCalls(provider));
        Assert.Equal("", UnsupportedTransferChecks.Problems("BlockStack", outcomes));
    }

    [Fact]
    public async Task NftTransfersAreRefused()
        => Assert.Equal("", UnsupportedTransferChecks.Problems("BlockStack", await UnsupportedTransferChecks.NftCalls(new BlockStackOASIS())));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ATransactionThatWasNeverSentIsNotReportedAsSent(bool activated)
    {
        var provider = new BlockStackOASIS { IsProviderActivated = activated };
        var request = new WalletTransactionRequest { FromWalletAddress = "sender", ToWalletAddress = "receiver", Amount = 1m };
        Assert.Equal("", UnsupportedTransferChecks.Problems("BlockStack",
        [
            UnsupportedTransferChecks.Read("SendTransaction (sync)", provider.SendTransaction("sender", "receiver", 1m, "memo")),
            UnsupportedTransferChecks.Read("SendTransaction", await provider.SendTransactionAsync("sender", "receiver", 1m, "memo")),
            UnsupportedTransferChecks.Read("SendTransaction (request, sync)", provider.SendTransaction(request)),
            UnsupportedTransferChecks.Read("SendTransaction (request)", await provider.SendTransactionAsync(request)),
            UnsupportedTransferChecks.Read("SendTransactionById", await provider.SendTransactionByIdAsync(System.Guid.NewGuid(), System.Guid.NewGuid(), 1m))
        ]));
    }
}
