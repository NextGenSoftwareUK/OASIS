using Xunit;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;

namespace NextGenSoftware.OASIS.API.Providers.ConnextOASIS.IntegrationTests
{
    /// <summary>Runs against a real PostgREST over a real Postgres `transfers` table seeded by the CI job
    /// (OASIS_CONNEXT_POSTGREST, loopback). Seed rows: transfer 0xaaa..a status Executed and 0xbbb..b status XCalled, both
    /// from origin_sender 0x1111111111111111111111111111111111111111.</summary>
    public class ConnextTransferTests
    {
        private const string Sender = "0x1111111111111111111111111111111111111111";
        private static string Rest()
        {
            var url = Environment.GetEnvironmentVariable("OASIS_CONNEXT_POSTGREST");
            Assert.False(string.IsNullOrWhiteSpace(url), "The CI job must provide the PostgREST fixture (OASIS_CONNEXT_POSTGREST).");
            Assert.True(new Uri(url!).IsLoopback);
            return url!;
        }

        private sealed class TxRequest : NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests.IGetWeb3TransactionsRequest
        {
            public string WalletAddress { get; set; } = Sender;
        }

        [Fact]
        public async Task GetTransactionsListsTransfersForSender()
        {
            var result = await new ConnextOASIS(Rest()).GetTransactionsAsync(new TxRequest());
            Assert.False(result.IsError, result.Message);
            Assert.Equal(2, result.Result.Count);
        }

        [Fact]
        public async Task GetTransactionStatusMapsExecutedAndXCalled()
        {
            var provider = new ConnextOASIS(Rest());
            Assert.Equal(BridgeTransactionStatus.Completed, (await provider.GetTransactionStatusAsync("0x" + new string('a', 64))).Result);
            Assert.Equal(BridgeTransactionStatus.Pending, (await provider.GetTransactionStatusAsync("0x" + new string('b', 64))).Result);
            Assert.Equal(BridgeTransactionStatus.NotFound, (await provider.GetTransactionStatusAsync("0x" + new string('c', 64))).Result);
        }

        [Fact]
        public async Task GenerateKeyPairReturnsEvmAddress()
        {
            var result = await new ConnextOASIS().GenerateKeyPairAsync();
            Assert.False(result.IsError, result.Message);
            Assert.Matches("^0x[0-9a-fA-F]{40}$", result.Result.WalletAddressLegacy);
        }
    
        private sealed class BalanceRequest : NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests.IGetWeb3WalletBalanceRequest
        {
            public string WalletAddress { get; set; } = "";
        }

        [Fact]
        public async Task GetBalanceReadsFundedAccountOverRpc()
        {
            var rpc = Environment.GetEnvironmentVariable("OASIS_EVM_RPC");
            var funded = Environment.GetEnvironmentVariable("OASIS_EVM_FUNDED_ADDRESS");
            Assert.False(string.IsNullOrWhiteSpace(rpc) || string.IsNullOrWhiteSpace(funded), "The CI job must provide the anvil fixture.");
            Assert.True(new Uri(rpc!).IsLoopback);
            var result = await new ConnextOASIS(Rest(), rpc).GetBalanceAsync(new BalanceRequest { WalletAddress = funded! });
            Assert.False(result.IsError, result.Message);
            Assert.True(result.Result > 0);
        }
    }
}
