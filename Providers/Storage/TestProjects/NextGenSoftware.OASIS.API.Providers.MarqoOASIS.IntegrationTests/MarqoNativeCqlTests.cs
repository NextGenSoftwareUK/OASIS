using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.MarqoOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class MarqoNativeCqlTests
{
    // The real backend is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("CosmicNativeCql")]
    public async Task SavedHolonsAreReturnedByNativeIdentityCql()
    {
        static string Required(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        // The shipped sandbox source reads http://marqo:8882; CI maps that host name to the same container.
        var writer = new MarqoOASIS(Required("COSMIC_MARQO_NATIVE_URL"), "oasis-sandbox");
        await NativeStorageCqlConformance.RunAsync(writer,
            ids => (NextGenSoftware.OASIS.API.Core.Interfaces.ICosmicQueryStorageProvider)MarqoOASIS.ForOwnedSandboxQueries(string.Join(",", ids.Select(id => id.ToString("D")))), Console.Out, deadline.Token);
    }
}
