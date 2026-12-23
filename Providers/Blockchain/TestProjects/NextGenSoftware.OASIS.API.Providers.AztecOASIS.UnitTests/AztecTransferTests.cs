using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Providers.TestSupport;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.Providers.AztecOASIS.Infrastructure.Services.Aztec;
using NextGenSoftware.OASIS.API.Providers.AztecOASIS.Models;

namespace NextGenSoftware.OASIS.API.Providers.AztecOASIS.UnitTests;

/// <summary>OASIS cannot sign for an Aztec account, so nothing that moves tokens may report success or reach the node.</summary>
[TestClass]
public class AztecTransferTests
{
    private const string Reply = "{\"noteId\":\"note-1\",\"transactionId\":\"tx-1\",\"status\":\"confirmed\",\"proofData\":\"proof\"}";

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task TokenTransfersAreRefused(bool activated)
    {
        using var node = new RecordingEndpoint(Reply);
        var provider = new AztecOASIS(node.Url) { IsProviderActivated = activated };
        Assert.AreEqual("", UnsupportedTransferChecks.Problems("Aztec", await UnsupportedTransferChecks.TokenCalls(provider), node.Requests.Count));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task BridgeTransfersAreRefused(bool activated)
    {
        using var node = new RecordingEndpoint(Reply);
        var provider = new AztecOASIS(node.Url) { IsProviderActivated = activated };
        Assert.AreEqual("", UnsupportedTransferChecks.Problems("Aztec", await UnsupportedTransferChecks.BridgeCalls(provider), node.Requests.Count));
    }

    [TestMethod]
    public async Task TheBridgeServiceRefusesToo()
    {
        using var node = new RecordingEndpoint(Reply);
        var bridge = new AztecBridgeService(new AztecAPIClient(node.Url, ""), "", "oasis_operator");
        Assert.AreEqual("", UnsupportedTransferChecks.Problems("Aztec", await UnsupportedTransferChecks.BridgeCalls(bridge), node.Requests.Count));
    }

    [TestMethod]
    public async Task AnUnverifiedZcashTransactionNeverMintsOrReleases()
    {
        using var node = new RecordingEndpoint(Reply);
        var provider = new AztecOASIS(node.Url) { IsProviderActivated = true };
        var note = new PrivateNote { NoteId = "note-1", OwnerPublicKey = "owner" };
        Assert.AreEqual("", UnsupportedTransferChecks.Problems("Aztec",
        [
            UnsupportedTransferChecks.Read("DepositFromZcash", await provider.DepositFromZcashAsync(1m, "unverified", note)),
            UnsupportedTransferChecks.Read("MintStablecoin", await provider.MintStablecoinAsync("owner", 1m, "unverified", "")),
            UnsupportedTransferChecks.Read("BurnStablecoin", await provider.BurnStablecoinAsync("owner", 1m, "position")),
            UnsupportedTransferChecks.Read("DeployToYieldStrategy", await provider.DeployToYieldStrategyAsync("owner", 1m, "strategy")),
            UnsupportedTransferChecks.Read("SeizeCollateral", await provider.SeizeCollateralAsync("owner", 1m))
        ], node.Requests.Count));
    }

    [TestMethod]
    public async Task AStatusThatWasNotReadIsAnError()
    {
        using var node = new RecordingEndpoint(Reply);
        IOASISBlockchainStorageProvider provider = new AztecOASIS(node.Url) { IsProviderActivated = true };
        var status = await provider.GetTransactionStatusAsync("anything");
        Assert.IsTrue(status.IsError, status.Message);
        Assert.AreEqual(UnsupportedTransferChecks.ErrorCode, status.ErrorCode);
        Assert.AreEqual(BridgeTransactionStatus.NotFound, status.Result);
    }

    /// <summary>A made-up address would receive funds that nobody can ever move.</summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task AnAccountTheChainWouldNotKnowIsNeverReturned(bool activated)
    {
        using var node = new RecordingEndpoint(Reply);
        var provider = new AztecOASIS(node.Url) { IsProviderActivated = activated };
        Assert.AreEqual("", UnsupportedTransferChecks.Problems("Aztec", await UnsupportedTransferChecks.KeyPairCalls(provider), node.Requests.Count));
    }
}
