using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.BitcoinOASIS.UnitTests;

/// <summary>Drafting a transaction locks nothing: a token lock or unlock refuses, and the node is never asked for a draft.</summary>
[TestClass]
public class BitcoinTokenLockTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task TokenLocksAndUnlocksAreRefused(bool activated)
    {
        using var node = new RecordingEndpoint("{\"result\":\"0200000000\",\"error\":null,\"id\":1}");
        var provider = new BitcoinOASIS(node.Url, "regtest") { IsProviderActivated = activated };
        var toLock = new LockWeb3TokenRequest { TokenAddress = "token", Amount = 1m, FromWalletAddress = "sender", FromWalletPrivateKey = UnsupportedTransferChecks.OwnerKey, LockId = Guid.NewGuid() };
        var toUnlock = new UnlockWeb3TokenRequest { TokenAddress = "token", LockId = Guid.NewGuid() };
        Assert.AreEqual("", UnsupportedTransferChecks.Problems("BitcoinOASIS",
        [
            UnsupportedTransferChecks.Read("LockToken", await provider.LockTokenAsync(toLock)),
            UnsupportedTransferChecks.Read("LockToken (sync)", provider.LockToken(toLock)),
            UnsupportedTransferChecks.Read("UnlockToken", await provider.UnlockTokenAsync(toUnlock)),
            UnsupportedTransferChecks.Read("UnlockToken (sync)", provider.UnlockToken(toUnlock))
        ], node.Requests.Count));
    }
}
