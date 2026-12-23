using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Providers.TestSupport;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MidenOASIS.UnitTests;

/// <summary>OASIS cannot sign for a Miden account, so nothing that moves tokens may report success or reach the node.</summary>
[TestClass]
public class MidenTransferTests
{
    private const string Reply = "{\"noteId\":\"note-1\",\"transactionId\":\"tx-1\",\"transactionHash\":\"tx-1\",\"proofData\":\"proof\",\"verified\":true,\"valid\":true}";

    [TestMethod]
    [DataRow(Reply, true)]
    [DataRow("null", true)]
    [DataRow(Reply, false)]
    public async Task TokenTransfersAreRefused(string reply, bool activated)
    {
        using var node = new RecordingEndpoint(reply);
        using var provider = new MidenOASIS(node.Url) { IsProviderActivated = activated };
        Assert.AreEqual("", UnsupportedTransferChecks.Problems("Miden", await UnsupportedTransferChecks.TokenCalls(provider), node.Requests.Count));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task BridgeTransfersAreRefused(bool activated)
    {
        using var node = new RecordingEndpoint(Reply);
        using var provider = new MidenOASIS(node.Url) { IsProviderActivated = activated };
        var outcomes = await UnsupportedTransferChecks.BridgeCalls((IOASISBlockchainStorageProvider)provider);
        outcomes.AddRange(await UnsupportedTransferChecks.BridgeCalls(provider.GetBridgeService()));
        Assert.AreEqual("", UnsupportedTransferChecks.Problems("Miden", outcomes, node.Requests.Count));
    }

    [TestMethod]
    public async Task AnUnverifiedZcashTransactionNeverMintsOrReleases()
    {
        using var node = new RecordingEndpoint(Reply);
        using var provider = new MidenOASIS(node.Url) { IsProviderActivated = true };
        Assert.AreEqual("", UnsupportedTransferChecks.Problems("Miden",
        [
            UnsupportedTransferChecks.Read("MintOnMiden", await provider.MintOnMidenAsync("owner", 1m, "unverified", "")),
            UnsupportedTransferChecks.Read("LockOnMiden", await provider.LockOnMidenAsync("owner", 1m, "zcash")),
            UnsupportedTransferChecks.Read("ReleaseFromMiden", await provider.ReleaseFromMidenAsync("owner", 1m, "zcash"))
        ], node.Requests.Count));
    }

    [TestMethod]
    public async Task AStatusThatWasNotReadIsAnError()
    {
        using var node = new RecordingEndpoint(Reply);
        using var provider = new MidenOASIS(node.Url) { IsProviderActivated = true };
        foreach (var status in new[]
        {
            await ((IOASISBlockchainStorageProvider)provider).GetTransactionStatusAsync("anything"),
            await provider.GetBridgeService().GetTransactionStatusAsync("anything")
        })
        {
            Assert.IsTrue(status.IsError, status.Message);
            Assert.AreEqual(UnsupportedTransferChecks.ErrorCode, status.ErrorCode);
            Assert.AreEqual(BridgeTransactionStatus.NotFound, status.Result);
        }
    }

    /// <summary>A made-up address would receive funds that nobody can ever move.</summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task AnAccountTheChainWouldNotKnowIsNeverReturned(bool activated)
    {
        using var node = new RecordingEndpoint("{\"publicKey\":\"public\",\"privateKey\":\"private\",\"seedPhrase\":\"seed\"}");
        using var provider = new MidenOASIS(node.Url) { IsProviderActivated = activated };
        var outcomes = await UnsupportedTransferChecks.KeyPairCalls(provider);
        foreach (var created in new[] { await provider.CreateAccountAsync(), await provider.GetBridgeService().CreateAccountAsync() })
            outcomes.Add(UnsupportedTransferChecks.Read("CreateAccount", new OASISResult<object> { IsError = created.IsError, ErrorCode = created.ErrorCode, Message = created.Message, Result = created.Result.PrivateKey }));
        foreach (var restored in new[] { await provider.RestoreAccountAsync(UnsupportedTransferChecks.OwnerKey), await provider.GetBridgeService().RestoreAccountAsync(UnsupportedTransferChecks.OwnerKey) })
            outcomes.Add(UnsupportedTransferChecks.Read("RestoreAccount", new OASISResult<object> { IsError = restored.IsError, ErrorCode = restored.ErrorCode, Message = restored.Message, Result = restored.Result.PrivateKey }));
        Assert.AreEqual("", UnsupportedTransferChecks.Problems("Miden", outcomes, node.Requests.Count));
    }
}
