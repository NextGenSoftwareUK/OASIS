using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.UnitTests;

[TestClass]
public class SqliteDatabaseDirectoryTests
{
    [TestMethod]
    public async Task ActivationCreatesTheDirectoryOfAConfiguredDatabaseFile()
    {
        var root = Path.Combine(Path.GetTempPath(), "oasis-sqlite-dir-" + Guid.NewGuid().ToString("N"));
        var file = Path.Combine(root, "data", "oasis.db");
        try
        {
            using (var provider = new SQLLiteDBOASIS($"Data Source={file};Pooling=False"))
            {
                var activated = await provider.ActivateProviderAsync();
                Assert.IsFalse(activated.IsError, activated.Message);
                Assert.IsTrue(File.Exists(file));
            }
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
