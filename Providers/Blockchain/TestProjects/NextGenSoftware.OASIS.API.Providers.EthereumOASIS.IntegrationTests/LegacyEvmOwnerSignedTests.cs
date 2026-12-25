using System.Numerics;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nethereum.Hex.HexTypes;
using Nethereum.RPC.Eth.DTOs;
using Nethereum.Web3;
using Nethereum.Web3.Accounts;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;


namespace NextGenSoftware.OASIS.API.Providers.EthereumOASIS.IntegrationTests;

// Real-chain checks (CI local Hardhat chain) that legacy EVM token and NFT operations are signed only by their owner's key, move exactly
// what was asked, and report the chain's real outcome.
public partial class EthereumOASISIntegrationTests
{
    [TestMethod]
    public async Task LegacyArbitrumBurnsExactlyTheRequestedAmountWithTheHoldersKey()
    {
        var token = await CreateTokenAsync(6);
        var holderKey = Nethereum.Signer.EthECKey.GenerateKey().GetPrivateKey();
        var holder = new Account(holderKey, ChainId).Address;
        await FundAsync(holder);
        var provider = new NextGenSoftware.OASIS.API.Providers.ArbitrumOASIS.ArbitrumOASIS(Host, PrivateKey, ChainId, token.Address);
        Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
        try
        {
            var minted = await provider.MintTokenAsync(new MintWeb3TokenRequest { MintedByAvatarId = Guid.NewGuid(), TokenAddress = token.Address,
                ToWalletAddress = holder, Amount = 10, SigningPrivateKeys = new List<string> { PrivateKey } });
            Assert.IsFalse(minted.IsError, minted.Message);
            Assert.AreEqual(10 * BigInteger.Pow(10, 6), await token.GetFunction("balanceOf").CallAsync<BigInteger>(holder));

            // Another wallet's key cannot burn the holder's tokens: refused before anything is sent.
            var deployer = new Account(PrivateKey, ChainId).Address;
            var deployerNonce = await NonceAsync(deployer);
            var foreign = await provider.BurnTokenAsync(new BurnWeb3TokenRequest { TokenAddress = token.Address, Amount = 1, FromWalletAddress = holder,
                OwnerPrivateKey = PrivateKey, OwnerPublicKey = "", OwnerSeedPhrase = "" });
            Assert.IsTrue(foreign.IsError);
            Assert.AreEqual(deployerNonce, await NonceAsync(deployer));

            var burned = await provider.BurnTokenAsync(new BurnWeb3TokenRequest { TokenAddress = token.Address, Amount = 1, FromWalletAddress = holder,
                OwnerPrivateKey = holderKey, OwnerPublicKey = "", OwnerSeedPhrase = "" });
            Assert.IsFalse(burned.IsError, burned.Message);
            Assert.AreEqual(9 * BigInteger.Pow(10, 6), await token.GetFunction("balanceOf").CallAsync<BigInteger>(holder));
            var receipt = await new Web3(Host).Eth.Transactions.GetTransactionReceipt.SendRequestAsync(burned.Result.TransactionResult);
            Assert.AreEqual(BigInteger.One, receipt.Status.Value);
            Assert.AreEqual(holder.ToLowerInvariant(), receipt.From.ToLowerInvariant());
        }
        finally { await provider.DeActivateProviderAsync(); }
    }

    [TestMethod]
    public async Task LegacyArbitrumNftSendIsSignedByTheOwnerAndCostsOnlyGas()
    {
        var deployer = new Account(PrivateKey, ChainId);
        var web3 = new Web3(deployer, Host);
        var folder = Path.GetDirectoryName(Environment.GetEnvironmentVariable("WEB3CORE_NATIVE_FIXTURE"))!;
        using var fixture = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(folder, "web3-nft-boundary.json")));
        var abi = fixture.RootElement.GetProperty("abi").GetRawText();
        var deployment = await web3.Eth.DeployContract.SendRequestAndWaitForReceiptAsync(abi,
            fixture.RootElement.GetProperty("bytecode").GetString(), deployer.Address, new HexBigInteger(8000000));
        var nft = web3.Eth.GetContract(abi, deployment.ContractAddress);
        var ownerKey = Nethereum.Signer.EthECKey.GenerateKey().GetPrivateKey();
        var owner = new Account(ownerKey, ChainId).Address;
        var outsiderKey = Nethereum.Signer.EthECKey.GenerateKey().GetPrivateKey();
        var outsider = new Account(outsiderKey, ChainId).Address;
        const string recipient = "0x3333333333333333333333333333333333333333";
        await FundAsync(owner); await FundAsync(outsider);
        var tokenId = new BigInteger(7);
        Assert.AreEqual(BigInteger.One, (await nft.GetFunction("seedToken").SendTransactionAndWaitForReceiptAsync(
            deployer.Address, new HexBigInteger(500000), null, null, owner, tokenId)).Status.Value);
        var provider = new NextGenSoftware.OASIS.API.Providers.ArbitrumOASIS.ArbitrumOASIS(Host, PrivateKey, ChainId, deployment.ContractAddress);
        Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
        try
        {
            // A non-owner cannot move the NFT, whether it names itself or the owner as the sender.
            foreach (var from in new[] { outsider, owner })
            {
                var refused = await provider.SendNFTAsync(new SendWeb3NFTRequest { FromWalletAddress = from, ToWalletAddress = recipient,
                    TokenId = tokenId.ToString(), Amount = 1, OwnerPrivateKey = outsiderKey, MemoText = "" });
                Assert.IsTrue(refused.IsError);
            }
            Assert.AreEqual(BigInteger.Zero, await NonceAsync(outsider));
            Assert.AreEqual(owner.ToLowerInvariant(), (await nft.GetFunction("ownerOf").CallAsync<string>(tokenId)).ToLowerInvariant());

            var before = await new Web3(Host).Eth.GetBalance.SendRequestAsync(owner);
            var sent = await provider.SendNFTAsync(new SendWeb3NFTRequest { FromWalletAddress = owner, ToWalletAddress = recipient,
                TokenId = tokenId.ToString(), Amount = 1, OwnerPrivateKey = ownerKey, MemoText = "" });
            Assert.IsFalse(sent.IsError, sent.Message);
            Assert.AreEqual(recipient.ToLowerInvariant(), (await nft.GetFunction("ownerOf").CallAsync<string>(tokenId)).ToLowerInvariant());
            var receipt = await new Web3(Host).Eth.Transactions.GetTransactionReceipt.SendRequestAsync(sent.Result.TransactionResult);
            Assert.AreEqual(owner.ToLowerInvariant(), receipt.From.ToLowerInvariant());
            var after = await new Web3(Host).Eth.GetBalance.SendRequestAsync(owner);
            Assert.AreEqual(before.Value - receipt.GasUsed.Value * receipt.EffectiveGasPrice.Value, after.Value, "The send moves no value; only gas is paid.");
        }
        finally { await provider.DeActivateProviderAsync(); }
    }

    [TestMethod]
    public async Task EthereumWithdrawOfARevertedTransferIsAnError()
    {
        // The bridge pool is an address that rejects value by the time the transfer is mined.
        var pool = new Account(Nethereum.Signer.EthECKey.GenerateKey().GetPrivateKey(), ChainId).Address;
        var senderKey = Nethereum.Signer.EthECKey.GenerateKey().GetPrivateKey();
        var sender = new Account(senderKey, ChainId).Address;
        await FundAsync(sender);
        var provider = new EthereumOASIS(Host, PrivateKey, ChainId, pool) { Web3Client = new Web3(Host) };
        typeof(EthereumOASIS).GetProperty("IsProviderActivated")!.SetValue(provider, true);
        var rpc = new Web3(Host).Client;
        var automineOff = false;
        try
        {
            await rpc.SendRequestAsync<bool>(new Nethereum.JsonRpc.Client.RpcRequest(1, "evm_setAutomine", false));
            automineOff = true;
            var pending = provider.WithdrawAsync(0.01m, sender, senderKey);
            var waited = TimeSpan.Zero;
            while ((await new Web3(Host).Eth.Transactions.GetTransactionCount.SendRequestAsync(sender, BlockParameter.CreatePending())).Value == 0)
            {
                Assert.IsTrue(waited < TimeSpan.FromSeconds(20), "The withdrawal was never submitted.");
                await Task.Delay(100); waited += TimeSpan.FromMilliseconds(100);
            }
            await rpc.SendRequestAsync<bool>(new Nethereum.JsonRpc.Client.RpcRequest(2, "hardhat_setCode", pool, "0x60006000fd"));
            await rpc.SendRequestAsync<string>(new Nethereum.JsonRpc.Client.RpcRequest(3, "evm_mine"));
            var result = await pending.WaitAsync(TimeSpan.FromSeconds(30));

            Assert.IsTrue(result.IsError, "A reverted transfer must not report success.");
            Assert.AreEqual("NATIVE_TRANSACTION_REVERTED", result.ErrorCode);
            Assert.IsFalse(result.Result.IsSuccessful);
            Assert.AreEqual(BridgeTransactionStatus.Canceled, result.Result.Status);
            Assert.AreEqual(BigInteger.Zero, (await new Web3(Host).Eth.GetBalance.SendRequestAsync(pool)).Value);
        }
        finally
        {
            await rpc.SendRequestAsync<bool>(new Nethereum.JsonRpc.Client.RpcRequest(4, "hardhat_setCode", pool, "0x"));
            if (automineOff) await rpc.SendRequestAsync<bool>(new Nethereum.JsonRpc.Client.RpcRequest(5, "evm_setAutomine", true));
        }
    }

    private static async Task FundAsync(string address)
    {
        var web3 = new Web3(new Account(PrivateKey, ChainId), Host);
        var funded = await web3.Eth.GetEtherTransferService().TransferEtherAndWaitForReceiptAsync(address, 1m);
        Assert.AreEqual(BigInteger.One, funded.Status.Value);
    }

    private static async Task<BigInteger> NonceAsync(string address)
        => (await new Web3(Host).Eth.Transactions.GetTransactionCount.SendRequestAsync(address)).Value;
}
