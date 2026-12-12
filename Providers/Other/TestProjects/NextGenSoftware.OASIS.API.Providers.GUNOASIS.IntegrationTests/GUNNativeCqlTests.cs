using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.GUNOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class GUNNativeCqlTests
{
    // The real backend is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("CosmicNativeCql")]
    public async Task SavedHolonsAreReturnedByNativeIdentityCql()
    {
        static string Required(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        var provider = new GUNOASIS(Required("COSMIC_GUN_NATIVE_URL"), System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, deadline.Token);
    }
}
