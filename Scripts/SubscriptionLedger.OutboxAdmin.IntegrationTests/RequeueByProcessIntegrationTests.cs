using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SubscriptionLedger.OutboxAdmin.IntegrationTests;

[TestClass]
public class RequeueByProcessIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task The_tool_requeues_a_deadletter_and_records_the_administrator()
    {
        var outcome = await RequeueByProcess.RunAsync();
        Assert.AreEqual(0, outcome.Exit);
        Assert.AreEqual("pending", outcome.State);
        Assert.IsTrue(outcome.ActorRecorded);
    }
}
