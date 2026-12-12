using System;
using System.Threading.Tasks;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.ThreeFoldOASIS.IntegrationTests
{
    /// <summary>Reads a twin created by //Alice on a real TFChain dev node started by the CI job
    /// (OASIS_TFCHAIN_RPC, OASIS_TFCHAIN_TWIN_ID, OASIS_TFCHAIN_TWIN_ACCOUNT, OASIS_TFCHAIN_TWIN_RELAY). Fails in CI when the fixture is missing.</summary>
    public class TfChainTwinReaderE2ETests
    {
        [Fact]
        public async Task LoadsTwinByIdAndByAccount()
        {
            var rpc = Environment.GetEnvironmentVariable("OASIS_TFCHAIN_RPC");
            if (string.IsNullOrWhiteSpace(rpc))
            {
                Assert.True(Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true", "The CI job must start a TFChain dev node.");
                return;
            }
            uint id = uint.Parse(Environment.GetEnvironmentVariable("OASIS_TFCHAIN_TWIN_ID")!);
            string account = Environment.GetEnvironmentVariable("OASIS_TFCHAIN_TWIN_ACCOUNT")!;
            using var reader = new TfChainTwinReader(rpc);

            var byId = await reader.LoadTwinAsync(id);
            Assert.False(byId.IsError, byId.Message);
            Assert.Equal(id, byId.Result.Id);
            Assert.Equal(account, byId.Result.AccountIdHex);
            Assert.Equal(Environment.GetEnvironmentVariable("OASIS_TFCHAIN_TWIN_RELAY"), byId.Result.Relay);

            var byAccount = await reader.LoadTwinByAccountAsync(Convert.FromHexString(account[2..]));
            Assert.False(byAccount.IsError, byAccount.Message);
            Assert.Equal(id, byAccount.Result.Id);

            var missing = await reader.LoadTwinAsync(uint.MaxValue);
            Assert.True(missing.IsError);

            var provider = new ThreeFoldOASIS("http://127.0.0.1:9?accessKey=k&secretKey=s&useSSL=false&tfchainRpc=" + Uri.EscapeDataString(rpc));
            var viaProvider = await provider.LoadTfChainTwinAsync(id);
            Assert.False(viaProvider.IsError, viaProvider.Message);
            Assert.Equal(account, viaProvider.Result.AccountIdHex);
        }
    }
}
