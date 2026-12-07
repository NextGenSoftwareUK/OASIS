using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.Web7.Core.IntegrationTests;

[TestClass]
public class SymbiosisStorageIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task Sessions_need_consent_and_persist_in_the_provider()
    {
        var outcome = await SymbiosisStorage.RunAsync();
        Assert.IsTrue(outcome.ConsentRefused);
        Assert.IsTrue(outcome.SessionReadBack);
        Assert.IsTrue(outcome.Joined);
    }
}
