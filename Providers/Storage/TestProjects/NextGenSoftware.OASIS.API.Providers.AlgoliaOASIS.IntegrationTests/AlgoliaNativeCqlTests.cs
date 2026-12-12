using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;
using Provider = NextGenSoftware.OASIS.API.Providers.AlgoliaOASIS.AlgoliaOASIS;

namespace NextGenSoftware.OASIS.API.Providers.AlgoliaOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class AlgoliaNativeCqlTests
{
    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task NativeCqlReturnsSavedPublicHolons()
    {
        static string Required(string name) => Environment.GetEnvironmentVariable(name)
            ?? throw new InvalidOperationException(name + " is required.");
        var provider = new Provider(Required("OASIS_ALGOLIA_APP_ID"), Required("OASIS_ALGOLIA_API_KEY"));
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, CancellationToken.None);
    }
}
