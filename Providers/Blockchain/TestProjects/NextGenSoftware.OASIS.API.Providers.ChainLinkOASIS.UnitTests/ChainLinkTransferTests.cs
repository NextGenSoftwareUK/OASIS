using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Providers.TestSupport;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS.UnitTests
{
    /// <summary>Every ChainLink send goes through the signed EVM code. Without a signing setup it says how to get one, and nothing is posted.</summary>
    public class ChainLinkTransferTests
    {
        private const string Sender = "0xf39Fd6e51aad88F6F4ce6aB8827279cffFb92266", Receiver = "0x70997970C51812dc3A010C7d01b50e0d17dc79C8";

        [Fact]
        public async Task NoSendIsPostedUnsigned()
        {
            // Everything an unsigned send would need to look successful.
            using var node = new RecordingEndpoint("{\"balance\":9000000000000000000,\"nonce\":0,\"result\":\"0xabc\"}");
            var provider = new ChainLinkOASIS(node.Url, "31337", "0x7a69") { IsProviderActivated = true };
            var token = new SendWeb3TokenRequest { FromWalletAddress = Sender, ToWalletAddress = Receiver, Amount = 1m };
            var nft = new SendWeb3NFTRequest { FromWalletAddress = Sender, ToWalletAddress = Receiver, TokenAddress = Receiver, TokenId = "1" };
            Guid from = Guid.NewGuid(), to = Guid.NewGuid();
            TransferOutcome[] outcomes =
            [
                UnsupportedTransferChecks.Read("SendToken", await provider.SendTokenAsync(token)),
                UnsupportedTransferChecks.Read("SendTransaction", await provider.SendTransactionAsync(Sender, Receiver, 1m, "memo")),
                UnsupportedTransferChecks.Read("SendTransactionById", await provider.SendTransactionByIdAsync(from, to, 1m)),
                UnsupportedTransferChecks.Read("SendTransactionByUsername", await provider.SendTransactionByUsernameAsync("from", "to", 1m)),
                UnsupportedTransferChecks.Read("SendTransactionByEmail", await provider.SendTransactionByEmailAsync("from@example.com", "to@example.com", 1m)),
                UnsupportedTransferChecks.Read("SendTransactionByDefaultWallet", await provider.SendTransactionByDefaultWalletAsync(from, to, 1m)),
                UnsupportedTransferChecks.Read("SendNFT", await provider.SendNFTAsync(nft)),
                UnsupportedTransferChecks.Read("LockNFT", await provider.LockNFTAsync(new LockWeb3NFTRequest { NFTTokenAddress = Receiver, Web3NFTId = Guid.NewGuid() })),
                UnsupportedTransferChecks.Read("UnlockNFT", await provider.UnlockNFTAsync(new UnlockWeb3NFTRequest { NFTTokenAddress = Receiver, Web3NFTId = Guid.NewGuid() })),
                UnsupportedTransferChecks.Read("WithdrawNFT", await provider.WithdrawNFTAsync(Receiver, "1", Sender, "key"))
            ];
            Assert.Equal("", string.Join(Environment.NewLine, outcomes.Where(o => !o.IsError || o.Result != null || o.Message?.Contains("ConfigureEvm") != true).Select(o => $"{o.Operation}: {o.Message}")));
            Assert.Empty(node.Requests);
        }
    }
}
