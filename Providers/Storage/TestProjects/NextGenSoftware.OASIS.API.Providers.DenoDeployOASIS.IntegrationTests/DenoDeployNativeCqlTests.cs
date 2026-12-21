using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.DenoDeployOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class DenoDeployNativeCqlTests
{
    private static string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");

    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task NativeCqlReturnsSavedPublicHolons()
    {
        var endpoint = new Uri(Env("OASIS_DENO_NATIVE_ENDPOINT"));
        Assert.IsTrue(endpoint.IsLoopback, "Only the owned loopback fixture is used.");
        var provider = new DenoDeployOASIS(endpoint, Env("OASIS_DENO_NATIVE_TOKEN"));
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, CancellationToken.None);
    }
}
