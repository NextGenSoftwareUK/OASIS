using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MongoReplicaSetCoordinator.IntegrationTests;

[TestClass]
public class InitThenPrimaryIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task Init_elects_a_primary_is_repeatable_and_reports_its_port()
    {
        var outcome = await InitThenPrimary.RunAsync();
        Assert.AreEqual(0, outcome.InitExit);
        Assert.AreEqual(0, outcome.SecondInitExit);
        Assert.AreEqual(outcome.ExpectedPort, outcome.PrimaryPort);
    }
}
