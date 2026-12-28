using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.RedshiftOASIS.UnitTests;

[TestClass, DoNotParallelize]
public class RedshiftFailedLookupTests
{
    [TestMethod]
    public async Task AnUnreachableStoreNeverSaysAnAccountDoesNotExist()
    {
        await FailedLookupConformance.AssertNeverNotFoundAsync(() => new RedshiftOASIS("Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=2"));
    }
}
