using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.MoralisOASIS.UnitTests;

[TestClass, DoNotParallelize]
public class MoralisFailedLookupTests
{
    [TestMethod]
    public async Task AnUnreachableStoreNeverSaysAnAccountDoesNotExist()
    {
        await FailedLookupConformance.AssertNeverNotFoundAsync(() => new MoralisOASIS("x", "http://127.0.0.1:1"));
    }
}
