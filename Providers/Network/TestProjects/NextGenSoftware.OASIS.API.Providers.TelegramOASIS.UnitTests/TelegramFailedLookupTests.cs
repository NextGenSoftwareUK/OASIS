using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.TelegramOASIS.UnitTests;

[TestClass, DoNotParallelize]
public class TelegramFailedLookupTests
{
    [TestMethod]
    public async Task AnUnreachableStoreNeverSaysAnAccountDoesNotExist()
    {
        await FailedLookupConformance.AssertNeverNotFoundAsync(() => new TelegramOASISProvider("1:x", "http://127.0.0.1:1", "mongodb://127.0.0.1:1/?serverSelectionTimeoutMS=1000"));
    }
}
