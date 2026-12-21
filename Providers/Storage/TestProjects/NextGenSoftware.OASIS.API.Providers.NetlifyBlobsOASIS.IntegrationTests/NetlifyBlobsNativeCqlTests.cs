using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.NetlifyBlobsOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class NetlifyBlobsNativeCqlTests
{
    private static string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");

    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task NativeCqlReturnsSavedPublicHolons()
    {
        var endpoint = new Uri(Env("OASIS_NETLIFY_NATIVE_ENDPOINT"));
        Assert.IsTrue(endpoint.IsLoopback, "Only the owned loopback fixture is used.");
        using var provider = NetlifyBlobsOASIS.FromRuntime("oasis-ci", Env("OASIS_NETLIFY_NATIVE_TOKEN"), endpoint, "oasis");
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, CancellationToken.None);
    }
}
