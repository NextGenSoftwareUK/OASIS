using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.LocalFileOASIS.UnitTests;

[TestClass, DoNotParallelize]
public class LocalFileFailedLookupTests
{
    [TestMethod]
    public async Task AnUnreachableStoreNeverSaysAnAccountDoesNotExist()
    {
        var folder = Directory.CreateTempSubdirectory("oasis-unreadable-").FullName;
        Directory.CreateDirectory(Path.Combine(folder, "Avatars"));
        File.WriteAllText(Path.Combine(folder, "Avatars", "damaged.json"), "{ not json");
        await FailedLookupConformance.AssertNeverNotFoundAsync(() => new LocalFileOASIS(storageDirectory: folder));
        Directory.Delete(folder, true);
    }
}
