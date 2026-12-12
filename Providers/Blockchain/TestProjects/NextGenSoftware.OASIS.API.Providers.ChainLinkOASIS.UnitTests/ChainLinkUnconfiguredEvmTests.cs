using System.Threading.Tasks;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS.UnitTests
{
    public class ChainLinkUnconfiguredEvmTests
    {
        [Fact]
        public async Task BridgeOperationsWithoutConfigureEvmSayHowToConfigure()
        {
            var provider = new global::NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS.ChainLinkOASIS("http://127.0.0.1:8545", "31337", "0x7a69");
            var deposit = await provider.DepositAsync(1m, "0x70997970C51812dc3A010C7d01b50e0d17dc79C8");
            Assert.True(deposit.IsError);
            Assert.Contains("ConfigureEvm", deposit.Message);
            var withdraw = await provider.WithdrawAsync(1m, "0x70997970C51812dc3A010C7d01b50e0d17dc79C8", "key");
            Assert.True(withdraw.IsError);
            Assert.Contains("ConfigureEvm", withdraw.Message);
        }
    }
}
