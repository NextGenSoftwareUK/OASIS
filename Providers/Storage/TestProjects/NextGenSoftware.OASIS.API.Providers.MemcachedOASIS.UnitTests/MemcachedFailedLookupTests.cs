using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.MemcachedOASIS.UnitTests;

[TestClass, DoNotParallelize]
public class MemcachedFailedLookupTests
{
    [TestMethod]
    public async Task AnUnreachableStoreNeverSaysAnAccountDoesNotExist()
    {
        await FailedLookupConformance.AssertNeverNotFoundAsync(() => new MemcachedOASIS("127.0.0.1", 1));
    }
}
