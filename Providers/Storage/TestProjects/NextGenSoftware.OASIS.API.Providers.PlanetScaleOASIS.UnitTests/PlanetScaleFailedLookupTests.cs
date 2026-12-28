using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.PlanetScaleOASIS.UnitTests;

[TestClass, DoNotParallelize]
public class PlanetScaleFailedLookupTests
{
    [TestMethod]
    public async Task AnUnreachableStoreNeverSaysAnAccountDoesNotExist()
    {
        await FailedLookupConformance.AssertNeverNotFoundAsync(() => new PlanetScaleOASIS("Server=127.0.0.1;Port=1;Database=x;User ID=x;Password=x;Connection Timeout=2"));
    }
}
