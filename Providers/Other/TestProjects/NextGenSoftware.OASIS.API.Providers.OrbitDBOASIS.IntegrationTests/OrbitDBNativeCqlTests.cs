using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.OrbitDBOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class OrbitDBNativeCqlTests
{
    // The real backend is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("CosmicNativeCql")]
    public async Task SavedHolonsAreReturnedByNativeIdentityCql()
    {
        static string Required(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        var provider = new OrbitDBOASIS(Required("COSMIC_ORBITDB_NATIVE_URL"), Required("OASIS_ORBITDB_STORAGE_TOKEN"), System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, deadline.Token);
    }
}
