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
        public async Task GetTransactionStatusReportsNotFoundForUnknownHash()
        {
            if (Fixture() is not var (rpc, _)) return;
            var provider = new ChainLinkOASIS(rpc);
            Assert.False((await provider.ActivateProviderAsync()).IsError);
            var result = await provider.GetTransactionStatusAsync("0x" + new string('0', 64));
            Assert.False(result.IsError, result.Message);
            Assert.Equal(BridgeTransactionStatus.NotFound, result.Result);
        }
    }
}
