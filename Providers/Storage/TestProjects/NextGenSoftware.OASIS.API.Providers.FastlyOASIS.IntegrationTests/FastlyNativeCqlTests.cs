using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.FastlyOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class FastlyNativeCqlTests
{
    private static string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");

    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task NativeCqlReturnsSavedPublicHolons()
    {
        var provider = new FastlyOASIS(new Uri(Env("OASIS_FASTLY_ASYNC_SERVICE")), Env("OASIS_FASTLY_SERVICE_TOKEN"));
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, CancellationToken.None);
    }
}
