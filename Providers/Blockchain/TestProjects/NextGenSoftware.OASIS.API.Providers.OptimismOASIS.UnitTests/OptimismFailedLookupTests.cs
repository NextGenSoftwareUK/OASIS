using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.OptimismOASIS.UnitTests;

[TestClass, DoNotParallelize]
public class OptimismFailedLookupTests
{
    [TestMethod]
    public async Task AnUnreachableStoreNeverSaysAnAccountDoesNotExist()
        => await FailedLookupConformance.AssertNeverNotFoundAsync(() => new OptimismOASIS(
            "http://127.0.0.1:1", new string('1', 64), "0x" + new string('1', 40), new System.Numerics.BigInteger(1)));
}
