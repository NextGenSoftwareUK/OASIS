using System.Threading.Tasks;
using Xunit;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.BaseOASIS.UnitTests;

public class BaseFailedLookupTests
{
    [Fact]
    public async Task AnUnreachableStoreNeverSaysAnAccountDoesNotExist()
        => await FailedLookupConformance.AssertNeverNotFoundAsync(() => new BaseOASIS(
            "http://127.0.0.1:1", new string('1', 64), new System.Numerics.BigInteger(1), "0x" + new string('1', 40)));
}
