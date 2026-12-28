using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.ArbitrumOASIS.UnitTests;

[TestClass, DoNotParallelize]
public class ArbitrumFailedLookupTests
{
    [TestMethod]
    public async Task AnUnreachableStoreNeverSaysAnAccountDoesNotExist()
    {
        await FailedLookupConformance.AssertNeverNotFoundAsync(() => new ArbitrumOASIS("http://127.0.0.1:1", new string('1', 64), 1, "0x" + new string('1', 40)));
    }
}
