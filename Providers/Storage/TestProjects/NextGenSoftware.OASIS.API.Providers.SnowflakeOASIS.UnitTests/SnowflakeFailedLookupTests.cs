using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.SnowflakeOASIS.UnitTests;

[TestClass, DoNotParallelize]
public class SnowflakeFailedLookupTests
{
    [TestMethod]
    public async Task AnUnreachableStoreNeverSaysAnAccountDoesNotExist()
    {
        await FailedLookupConformance.AssertNeverNotFoundAsync(() => new SnowflakeOASIS("account=unreachable;user=x;password=x;host=127.0.0.1;port=1;scheme=http;connection_timeout=2;maxHttpRetries=1"));
    }
}
