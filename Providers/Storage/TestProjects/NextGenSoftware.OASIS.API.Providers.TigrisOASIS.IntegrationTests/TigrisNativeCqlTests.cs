using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.TigrisOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class TigrisNativeCqlTests
{
    // The real backend is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("CosmicNativeCql")]
    public async Task SavedHolonsAreReturnedByNativeIdentityCql()
    {
        static string Required(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        // Tigris is S3 compatible; CI runs the provider against a throwaway S3 server.
        var provider = new TigrisOASIS(Required("AWS_ACCESS_KEY_ID"), Required("AWS_SECRET_ACCESS_KEY"), "cosmic-cql", Required("COSMIC_TIGRIS_NATIVE_URL"));
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, deadline.Token);
    }
}
