using Web7SignalPurge.TestHarness;
using Xunit;

namespace Web7SignalPurge.IntegrationTests;

public sealed class DryRunTests
{
    [Fact]
    public Task ADryRunAgainstARealStoreDeletesNothing() => DryRun.RunAsync();
}
