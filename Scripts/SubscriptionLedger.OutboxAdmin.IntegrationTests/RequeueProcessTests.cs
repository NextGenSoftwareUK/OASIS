using SubscriptionLedger.OutboxAdmin.TestHarness;
using Xunit;

namespace SubscriptionLedger.OutboxAdmin.IntegrationTests;

public sealed class RequeueProcessTests
{
    [Fact]
    public Task TheCommandRequeuesADeadletterInRealMongo() => RequeueRun.RunAsync();
}
