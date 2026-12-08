using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.CeramicOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class CeramicNativeCqlTests
{
    private static string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");

    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task NativeCqlReturnsSavedPublicHolons()
    {
        var provider = new CeramicOASIS(Env("OASIS_CERAMIC_ASYNC_SERVICE"), Env("OASIS_CERAMIC_STORAGE_TOKEN"), RandomNumberGenerator.GetBytes(32));
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, CancellationToken.None);
    }
}
