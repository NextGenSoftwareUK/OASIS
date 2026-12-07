using Microsoft.VisualStudio.TestTools.UnitTesting;
using Spectre.Console.TestHarness;

namespace Spectre.Console.IntegrationTests;

[TestClass]
public class RenderToFileTests
{
    [TestMethod, TestCategory("Integration")]
    public void A_redirected_console_writes_plain_text()
    {
        var directory = Directory.CreateTempSubdirectory("spectre-test-");
        try { RenderToFile.Run(Path.Combine(directory.FullName, "out.txt")); }
        finally { directory.Delete(true); }
    }
}
