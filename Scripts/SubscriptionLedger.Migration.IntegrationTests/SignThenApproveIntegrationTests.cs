using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SubscriptionLedger.Migration.IntegrationTests;

[TestClass]
public class SignThenApproveIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task A_signed_manifest_is_approved_and_a_changed_one_is_rejected()
    {
        var outcome = await SignThenApprove.RunAsync();
        Assert.IsTrue(outcome.Approved);
        Assert.IsTrue(outcome.TamperedRejected);
    }
}
