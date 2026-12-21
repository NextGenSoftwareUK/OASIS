using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.LanceDBOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class LanceDbNativeCqlTests
{
    // The real backend is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("CosmicNativeCql")]
    public async Task SavedHolonsAreReturnedByNativeIdentityCql()
    {
        var target = Environment.GetEnvironmentVariable("COSMIC_LANCEDB_NATIVE_STORE")
            ?? throw new InvalidOperationException("COSMIC_LANCEDB_NATIVE_STORE is required.");
        var provider = new LanceDBOASIS(target);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, deadline.Token);
    }
}
