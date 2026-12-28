using SubscriptionLedger.Migration.TestHarness;
using Xunit;

namespace SubscriptionLedger.Migration.IntegrationTests;

public sealed class SigningTests
{
    [Fact]
    public Task SignedManifestPassesProductionApprovalAndAnEditedOneDoesNot() => SigningRun.SignAndVerifyAsync();
}
