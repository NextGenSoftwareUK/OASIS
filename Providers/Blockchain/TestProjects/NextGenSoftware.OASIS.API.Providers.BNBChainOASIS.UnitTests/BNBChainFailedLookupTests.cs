using System.Threading.Tasks;
using Xunit;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.BNBChainOASIS.UnitTests;

public class BNBChainFailedLookupTests
{
    [Fact]
    public async Task AnUnreachableStoreNeverSaysAnAccountDoesNotExist()
        => await FailedLookupConformance.AssertNeverNotFoundAsync(() => new BNBChainOASIS(
            "http://127.0.0.1:1", new string('1', 64), "0x" + new string('1', 40), new System.Numerics.BigInteger(1)));
}
