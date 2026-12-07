using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;
using Provider = NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS.CloudflareD1OASIS;

namespace NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class CloudflareD1NativeCqlTests
{
    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task NativeCqlReturnsSavedPublicHolons()
    {
        var endpoint = new Uri(Environment.GetEnvironmentVariable("OASIS_D1_NATIVE_ENDPOINT")
            ?? throw new InvalidOperationException("OASIS_D1_NATIVE_ENDPOINT is required."));
        Assert.IsTrue(endpoint.IsLoopback, "Only the owned loopback fixture is used.");
        using var provider = Provider.FromLocalExplorer(endpoint, "oasis-ci");
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, CancellationToken.None);
    }
}
