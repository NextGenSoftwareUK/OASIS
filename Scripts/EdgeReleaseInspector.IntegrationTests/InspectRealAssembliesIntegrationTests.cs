using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EdgeReleaseInspector.IntegrationTests;

[TestClass]
public class InspectRealAssembliesIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task A_release_without_its_packages_is_refused_after_the_api_and_closure_checks()
    {
        var outcome = await InspectRealAssemblies.RunAsync();
        Assert.IsTrue(outcome.EdgeMembers > 0 && outcome.FullMembers > 0, outcome.Errors);
        Assert.AreNotEqual(0, outcome.ExitCode);
        StringAssert.Contains(outcome.Errors, "missing required NuGet packages");
        Assert.IsFalse(outcome.WroteAcceptance);
    }
}
