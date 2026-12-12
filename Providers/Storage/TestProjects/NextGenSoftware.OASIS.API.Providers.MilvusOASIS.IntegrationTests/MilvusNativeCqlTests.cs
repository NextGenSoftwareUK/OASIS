using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.MilvusOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class MilvusNativeCqlTests
{
    // The real backend is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("CosmicNativeCql")]
    public async Task SavedHolonsAreReturnedByNativeIdentityCql()
    {
        var target = Environment.GetEnvironmentVariable("COSMIC_MILVUS_NATIVE_URL")
            ?? throw new InvalidOperationException("COSMIC_MILVUS_NATIVE_URL is required.");
        var provider = new MilvusOASIS(target);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, deadline.Token);
    }
}
