using Nethereum.Web3;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.MoralisOASIS.IntegrationTests
{
    /// <summary>SendNFT and BurnNFT against contracts/TestNft.sol deployed by the CI job on a disposable anvil node
    /// (OASIS_EVM_RPC, OASIS_EVM_FUNDED_KEY, OASIS_TEST_NFT). Token 1 is minted to the funded account by the job.</summary>
    public class MoralisNftWriteTests
    {
        private const string OwnerOfAbi = "[{\"inputs\":[{\"name\":\"tokenId\",\"type\":\"uint256\"}],\"name\":\"ownerOf\",\"outputs\":[{\"name\":\"\",\"type\":\"address\"}],\"stateMutability\":\"view\",\"type\":\"function\"}]";

        [Fact]
        public async Task SendThenBurnOnAnvil()
        {
            var rpc = Environment.GetEnvironmentVariable("OASIS_EVM_RPC");
            var key = Environment.GetEnvironmentVariable("OASIS_EVM_FUNDED_KEY");
            var nft = Environment.GetEnvironmentVariable("OASIS_TEST_NFT");
            if (string.IsNullOrWhiteSpace(rpc) || string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(nft))
            {
                Assert.True(Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true", "The CI job must start anvil and deploy TestNft.");
                return;
            }
            var receiverKey = Nethereum.Signer.EthECKey.GenerateKey();
            var receiver = receiverKey.GetPublicAddress();
            var provider = new NextGenSoftware.OASIS.API.Providers.MoralisOASIS.MoralisOASIS("unused-for-writes") { RpcUrl = rpc };
            var ownerOf = new Web3(rpc).Eth.GetContract(OwnerOfAbi, nft).GetFunction("ownerOf");

            var sent = await provider.SendNFTAsync(new SendWeb3NFTRequest { TokenAddress = nft, TokenId = "1", ToWalletAddress = receiver, OwnerPrivateKey = key });
            Assert.False(sent.IsError, sent.Message);
            Assert.Equal(receiver.ToLowerInvariant(), (await ownerOf.CallAsync<string>(1)).ToLowerInvariant());

            // Fund the receiver so it can pay gas for the burn.
            var funder = new Web3(new Nethereum.Web3.Accounts.Account(key, 31337), rpc);
            await funder.Eth.GetEtherTransferService().TransferEtherAndWaitForReceiptAsync(receiver, 1m);
            var burnt = await provider.BurnNFTAsync(new BurnWeb3NFTRequest { NFTTokenAddress = nft, TokenId = "1", OwnerPrivateKey = receiverKey.GetPrivateKey(), OwnerPublicKey = receiver, OwnerSeedPhrase = "" });
            Assert.False(burnt.IsError, burnt.Message);
            await Assert.ThrowsAnyAsync<Exception>(() => ownerOf.CallAsync<string>(1));

            var notOwner = await provider.BurnNFTAsync(new BurnWeb3NFTRequest { NFTTokenAddress = nft, TokenId = "1", OwnerPrivateKey = key, OwnerPublicKey = "", OwnerSeedPhrase = "" });
            Assert.True(notOwner.IsError);
        }
    }
}
