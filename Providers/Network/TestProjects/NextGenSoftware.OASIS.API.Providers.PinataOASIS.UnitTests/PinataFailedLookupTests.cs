using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.PinataOASIS.UnitTests;

[TestClass, DoNotParallelize]
public class PinataFailedLookupTests
{
    [TestMethod]
    public async Task AnUnreachableStoreNeverSaysAnAccountDoesNotExist()
    {
        await FailedLookupConformance.AssertNeverNotFoundAsync(() => new PinataOASIS("http://127.0.0.1:1", "x", "x", "x", "http://127.0.0.1:1"));
    }
}
