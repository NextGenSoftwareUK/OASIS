using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.Edge.Messaging.IntegrationTests;

[TestClass]
public class MessagingEndToEndIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task Sent_and_synced_messages_survive_a_store_reload()
    {
        var outcome = await MessagingEndToEnd.RunAsync();
        Assert.AreEqual(EdgeMessageState.Queued, outcome.SentState);
        Assert.AreEqual(1, outcome.NewFromServer);
        Assert.AreEqual("/api/messaging/sync", outcome.RequestPath);
        CollectionAssert.AreEqual(new[] { "hello", "hi back" }, outcome.ReloadedContents);
    }
}
