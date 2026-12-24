using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS.IntegrationTests
{
    /// <summary>Balance and transaction status against a disposable local EVM node (for example anvil) on a loopback RPC.
    /// Set OASIS_EVM_RPC and OASIS_EVM_FUNDED_ADDRESS; without them the tests exit without asserting.</summary>
    public class ChainLinkWalletTests
    {
        private sealed class BalanceRequest : NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests.IGetWeb3WalletBalanceRequest
        {
            public string WalletAddress { get; set; } = "";
        }

        private static (string rpc, string funded)? Fixture()
        {
            var rpc = Environment.GetEnvironmentVariable("OASIS_EVM_RPC");
            var funded = Environment.GetEnvironmentVariable("OASIS_EVM_FUNDED_ADDRESS");
            if (string.IsNullOrWhiteSpace(rpc) || string.IsNullOrWhiteSpace(funded))
            {
                Assert.True(Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true", "The CI job must provide the anvil fixture.");
                return null;
            }
            Assert.True(new Uri(rpc).IsLoopback, "The fixture must be a local node.");
            return (rpc, funded);
        }

        private const string AnvilKey0 = "0xac0974bec39a17e36ba4a6b4d238ff944bacb478cbed5efcae784d7bf4f2ff80";
        private const string AnvilAccount1 = "0x70997970C51812dc3A010C7d01b50e0d17dc79C8";

        [Fact]
        public async Task BridgeDepositAndWithdrawMoveNativeCoinThroughSharedEvmCore()
        {
            if (Fixture() is not var (rpc, funded)) return;
            var unconfigured = new ChainLinkOASIS(rpc, "31337", "0x7a69");
            var refused = await unconfigured.DepositAsync(1m, AnvilAccount1);
            Assert.True(refused.IsError);
            Assert.Contains("ConfigureEvm", refused.Message);

            var deployer = new Nethereum.Web3.Web3(new Nethereum.Web3.Accounts.Account(AnvilKey0, 31337), rpc);
            var receipt = await NextGenSoftware.OASIS.API.Providers.EthereumOASIS.NextGenSoftwareOASISService
                .DeployContractAndWaitForReceiptAsync(deployer, new NextGenSoftware.OASIS.API.Providers.EthereumOASIS.ContractDefinition.NextGenSoftwareOASISDeployment());
            Assert.False(receipt.HasErrors(), "The storage contract deployment failed.");

            var provider = new ChainLinkOASIS(rpc, "31337", "0x7a69");
            provider.ConfigureEvm(AnvilKey0, receipt.ContractAddress);
            var reader = new Nethereum.Web3.Web3(rpc);
            var before = (await reader.Eth.GetBalance.SendRequestAsync(AnvilAccount1)).Value;

            var deposit = await provider.DepositAsync(0.5m, AnvilAccount1);
            Assert.False(deposit.IsError, deposit.Message);
            var afterDeposit = (await reader.Eth.GetBalance.SendRequestAsync(AnvilAccount1)).Value;
            Assert.Equal(before + System.Numerics.BigInteger.Parse("500000000000000000"), afterDeposit);

            var withdraw = await provider.WithdrawAsync(0.25m, funded, AnvilKey0);
            Assert.False(withdraw.IsError, withdraw.Message);

            // A payment that names only an address has no owner's key, and the server's own key does not sign it.
            var unsigned = await provider.SendTransactionAsync(funded, AnvilAccount1, 0.5m, "memo");
            Assert.True(unsigned.IsError);
            Assert.Equal("OWNER_KEY_REQUIRED", unsigned.ErrorCode);
            Assert.Equal(afterDeposit, (await reader.Eth.GetBalance.SendRequestAsync(AnvilAccount1)).Value);
        }

        [Fact]
        public async Task GetBalanceReadsFundedAccount()
        {
            if (Fixture() is not var (rpc, funded)) return;
            var provider = new ChainLinkOASIS(rpc);
            Assert.False((await provider.ActivateProviderAsync()).IsError);
            var result = await provider.GetBalanceAsync(new BalanceRequest { WalletAddress = funded });
            Assert.False(result.IsError, result.Message);
            Assert.True(result.Result > 0);
        }

        [Fact]
        public async Task GetTransactionsFindsNativeTransferSentOnAnvil()
        {
            if (Fixture() is not var (rpc, funded)) return;
            var provider = new ChainLinkOASIS(rpc);
            Assert.False((await provider.ActivateProviderAsync()).IsError);
            // anvil's first account is unlocked, so the node signs the transfer itself.
            var web3 = new Nethereum.Web3.Web3(rpc);
            const string recipient = "0x70997970C51812dc3A010C7d01b50e0d17dc79C8";
            var hash = await web3.TransactionManager.SendTransactionAsync(new Nethereum.RPC.Eth.DTOs.TransactionInput { From = funded, To = recipient, Value = new Nethereum.Hex.HexTypes.HexBigInteger(Nethereum.Util.UnitConversion.Convert.ToWei(1)) });
            Assert.False(string.IsNullOrEmpty(hash));
            var result = await provider.GetTransactionsAsync(new NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests.GetWeb3TransactionsRequest { WalletAddress = recipient });
            Assert.False(result.IsError, result.Message);
            Assert.Contains(result.Result, t => t.Description.Contains(hash) && string.Equals(t.ToWalletAddress, recipient, StringComparison.OrdinalIgnoreCase) && t.Amount == 1d);
        }

        [Fact]
        public async Task GetTransactionStatusReportsNotFoundForUnknownHash()
        {
            if (Fixture() is not var (rpc, _)) return;
            var provider = new ChainLinkOASIS(rpc);
            Assert.False((await provider.ActivateProviderAsync()).IsError);
            var result = await provider.GetTransactionStatusAsync("0x" + new string('0', 64));
            Assert.False(result.IsError, result.Message);
            Assert.Equal(BridgeTransactionStatus.NotFound, result.Result);
        }
    
        [Fact]
        public async Task CreateAndRestoreAccountsFollowBip44()
        {
            var provider = new ChainLinkOASIS();
            // Foundry/anvil's published test mnemonic: account 0 is 0xf39F...2266.
            var restored = await provider.RestoreAccountAsync("test test test test test test test test test test test junk");
            Assert.False(restored.IsError, restored.Message);
            Assert.Equal("0xf39Fd6e51aad88F6F4ce6aB8827279cffFb92266", restored.Result.PublicKey);
            Assert.EndsWith("ac0974bec39a17e36ba4a6b4d238ff944bacb478cbed5efcae784d7bf4f2ff80", restored.Result.PrivateKey);

            var created = await provider.CreateAccountAsync();
            Assert.False(created.IsError, created.Message);
            Assert.Equal(12, created.Result.SeedPhrase.Split(' ').Length);
            var again = await provider.RestoreAccountAsync(created.Result.SeedPhrase);
            Assert.Equal(created.Result.PublicKey, again.Result.PublicKey);
            Assert.True((await provider.RestoreAccountAsync("")).IsError);
        }
    }
}
