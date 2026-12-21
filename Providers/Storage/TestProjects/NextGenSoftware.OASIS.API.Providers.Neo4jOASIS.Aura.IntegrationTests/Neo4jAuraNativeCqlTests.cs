using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Aura.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class Neo4jAuraNativeCqlTests
{
    // The real backend is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("CosmicNativeCql")]
    public async Task SavedHolonsAreReturnedByNativeIdentityCql()
    {
        static string Required(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        var provider = new global::NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Aura.Neo4jOASIS(Required("COSMIC_NEO4J_NATIVE_URL"), "neo4j", Required("COSMIC_NEO4J_NATIVE_PASSWORD"));
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, deadline.Token);
    }
}
