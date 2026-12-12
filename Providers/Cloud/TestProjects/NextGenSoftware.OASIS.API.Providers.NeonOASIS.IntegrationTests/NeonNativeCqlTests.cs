using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.NeonOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class NeonNativeCqlTests
{
    // The real backend is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("CosmicNativeCql")]
    public async Task SavedHolonsAreReturnedByNativeIdentityCql()
    {
        static string Required(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        var provider = new NeonOASIS(Required("COSMIC_NEON_NATIVE_CONNECTION"), usePooler: false);
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, deadline.Token);
    }
}
