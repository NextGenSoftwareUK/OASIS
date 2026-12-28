using System.Threading.Tasks;
using Xunit;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.AvalancheOASIS.UnitTests;

public class AvalancheFailedLookupTests
{
    [Fact]
    public async Task AnUnreachableStoreNeverSaysAnAccountDoesNotExist()
        => await FailedLookupConformance.AssertNeverNotFoundAsync(() => new AvalancheOASIS(
            "http://127.0.0.1:1", new string('1', 64), "0x" + new string('1', 40), new System.Numerics.BigInteger(1)));
}
