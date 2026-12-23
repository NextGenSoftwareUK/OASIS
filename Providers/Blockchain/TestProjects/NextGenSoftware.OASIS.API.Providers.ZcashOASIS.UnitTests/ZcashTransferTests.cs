using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Providers.TestSupport;
using NextGenSoftware.OASIS.API.Providers.ZcashOASIS.Infrastructure.Services.Zcash;

namespace NextGenSoftware.OASIS.API.Providers.ZcashOASIS.UnitTests;

/// <summary>The node wallet belongs to the operator, not to an avatar, so OASIS never spends from it for a caller.</summary>
[TestClass]
public class ZcashTransferTests
{
    private const string Reply = "{\"result\":\"opid-1\"}";

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task TokenAndBridgeTransfersAreRefused(bool activated)
    {
        using var node = new RecordingEndpoint(Reply);
        IOASISBlockchainStorageProvider provider = new ZcashOASIS(node.Url, "user", "password") { IsProviderActivated = activated };
        var outcomes = await UnsupportedTransferChecks.TokenCalls(provider);
        outcomes.AddRange(await UnsupportedTransferChecks.BridgeCalls(provider));
        outcomes.AddRange(await UnsupportedTransferChecks.BridgeCalls(new ZcashBridgeService(new ZcashRPCClient(node.Url, "user", "password"))));
        Assert.AreEqual("", UnsupportedTransferChecks.Problems("Zcash", outcomes, node.Requests.Count));
    }

    [TestMethod]
    public async Task TheBridgePoolIsNeverSpentOnAnUnverifiedLock()
    {
        using var node = new RecordingEndpoint(Reply);
        var provider = new ZcashOASIS(node.Url, "user", "password") { IsProviderActivated = true };
        Assert.AreEqual("", UnsupportedTransferChecks.Problems("Zcash",
        [
            UnsupportedTransferChecks.Read("LockZECForBridge", await provider.LockZECForBridgeAsync(1m, "Aztec", "receiver")),
            UnsupportedTransferChecks.Read("ReleaseZEC", await provider.ReleaseZECAsync("unverified", 1m, "receiver"))
        ], node.Requests.Count));
    }

    [TestMethod]
    [DataRow("{\"result\":{\"confirmations\":10}}", BridgeTransactionStatus.Completed)]
    [DataRow("{\"result\":{\"confirmations\":9}}", BridgeTransactionStatus.Pending)]
    [DataRow("{\"result\":{\"confirmations\":0}}", BridgeTransactionStatus.Pending)]
    [DataRow("{\"result\":{\"confirmations\":-1}}", BridgeTransactionStatus.Canceled)]
    [DataRow("{\"result\":{}}", null)]
    [DataRow("{\"result\":null}", null)]
    [DataRow("{\"error\":{\"message\":\"unknown\"}}", null)]
    public async Task ATransactionIsCompleteOnlyOnceItIsConfirmed(string reply, BridgeTransactionStatus? expected)
    {
        using var node = new RecordingEndpoint(reply);
        IOASISBlockchainStorageProvider provider = new ZcashOASIS(node.Url, "user", "password") { IsProviderActivated = true };
        foreach (var status in new[]
        {
            await provider.GetTransactionStatusAsync("tx"),
            await new ZcashBridgeService(new ZcashRPCClient(node.Url, "user", "password")).GetTransactionStatusAsync("tx")
        })
        {
            Assert.AreEqual(expected == null, status.IsError, status.Message);
            Assert.AreEqual(expected ?? BridgeTransactionStatus.NotFound, status.Result);
        }
    }

    /// <summary>The account is the address the node made, with the spending key that controls it.</summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task ANewAccountIsTheNodesAddressWithItsOwnSpendingKey(bool keyExported)
    {
        using var node = new RecordingEndpoint((_, body) =>
            body.Contains("z_getnewaddress") ? "{\"result\":\"zs1address\"}" :
            body.Contains("z_exportviewingkey") ? "{\"result\":\"viewing-key\"}" :
            body.Contains("z_exportkey") && keyExported ? "{\"result\":\"spending-key\"}" :
            "{\"error\":{\"message\":\"refused\"}}");
        var provider = new ZcashOASIS(node.Url, "user", "password") { IsProviderActivated = true };

        var created = await provider.CreateAccountAsync();

        Assert.AreEqual(!keyExported, created.IsError, created.Message);
        Assert.AreEqual(keyExported ? "zs1address" : null, created.Result.PublicKey);
        Assert.AreEqual(keyExported ? "spending-key" : null, created.Result.PrivateKey);
        Assert.AreEqual(keyExported ? "" : null, created.Result.SeedPhrase);
        Assert.IsFalse(created.Message?.Contains("spending-key") == true, "The spending key is in the message.");

        var requests = node.Requests.Count;
        Assert.IsTrue((await provider.RestoreAccountAsync("synthetic recovery phrase")).IsError);
        Assert.AreEqual(requests, node.Requests.Count);
    }
}
