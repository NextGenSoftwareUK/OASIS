using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.CardanoOASIS.UnitTests;

/// <summary>OASIS signs no Cardano transfer, so nothing that moves tokens or NFTs may report success or reach the node.</summary>
[TestClass]
public class CardanoTransferTests
{
    private const string Reply = "{\"result\":\"tx-1\",\"tx_hash\":\"tx-1\"}";
    private const string NftReply = "{\"result\":{\"txHash\":\"tx-1\"}}";

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task TokenAndBridgeTransfersAreRefused(bool activated)
    {
        using var node = new RecordingEndpoint(Reply);
        IOASISBlockchainStorageProvider provider = new CardanoOASIS(node.Url, "preprod") { IsProviderActivated = activated };
        var outcomes = await UnsupportedTransferChecks.TokenCalls(provider);
        outcomes.AddRange(await UnsupportedTransferChecks.BridgeCalls(provider));
        Assert.AreEqual("", UnsupportedTransferChecks.Problems("Cardano", outcomes, node.Requests.Count));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task NftTransfersAreRefused(bool activated)
    {
        using var node = new RecordingEndpoint(NftReply);
        var provider = new CardanoOASIS(node.Url, "preprod") { IsProviderActivated = activated };
        Assert.AreEqual("", UnsupportedTransferChecks.Problems("Cardano", await UnsupportedTransferChecks.NftCalls(provider), node.Requests.Count));
    }

    [TestMethod]
    public async Task AnUnsignedTransactionIsNeverSubmitted()
    {
        using var node = new RecordingEndpoint((path, _) => path.EndsWith("/utxos", StringComparison.Ordinal)
            ? "[{\"tx_hash\":\"in\",\"output_index\":0,\"amount\":{\"quantity\":9000000}}]" : Reply);
        var provider = new CardanoOASIS(node.Url, "preprod") { IsProviderActivated = true };
        Assert.AreEqual("", UnsupportedTransferChecks.Problems("Cardano",
        [
            UnsupportedTransferChecks.Read("SendTransaction", await provider.SendTransactionAsync("sender", "receiver", 1m, "memo"))
        ], node.Requests.Count));
    }
}
