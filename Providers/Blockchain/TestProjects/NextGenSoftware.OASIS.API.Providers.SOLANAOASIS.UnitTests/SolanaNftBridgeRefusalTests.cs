using System.Net;
using System.Net.Sockets;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.UnitTests;

[TestClass]
public class SolanaNftBridgeRefusalTests
{
    [TestMethod]
    public async Task NftBridgeRoutesRefuseWithoutTouchingTheRpc()
    {
        // A real loopback listener stands in for the RPC: any request the provider made would be pending on it.
        var rpc = new TcpListener(IPAddress.Loopback, 0);
        rpc.Start();
        try
        {
            var wallet = new Solnet.Wallet.Account();
            var provider = new SolanaOASIS($"http://127.0.0.1:{((IPEndPoint)rpc.LocalEndpoint).Port}",
                wallet.PrivateKey.Key, wallet.PublicKey.Key);
            var mint = new Solnet.Wallet.Account().PublicKey.Key;

            Refused(await provider.LockNFTAsync(new LockWeb3NFTRequest { NFTTokenAddress = mint }));
            Refused(await provider.UnlockNFTAsync(new UnlockWeb3NFTRequest { NFTTokenAddress = mint }));
            Refused(provider.LockNFT(new LockWeb3NFTRequest { NFTTokenAddress = mint }));
            Refused(provider.UnlockNFT(new UnlockWeb3NFTRequest { NFTTokenAddress = mint }));
            Refused(await provider.WithdrawNFTAsync(mint, "1", wallet.PublicKey.Key, wallet.PrivateKey.Key));
            Refused(await provider.DepositNFTAsync(mint, "1", wallet.PublicKey.Key));

            Assert.IsFalse(rpc.Pending(), "A refused bridge route contacted the RPC.");
        }
        finally { rpc.Stop(); }
    }

    private static void Refused<T>(OASISResult<T> result)
    {
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("SOLANA_NFT_BRIDGE_UNSUPPORTED", result.ErrorCode);
        StringAssert.Contains(result.Message, "Nothing was sent to the chain.");
    }
}
