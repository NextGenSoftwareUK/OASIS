using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.ArweaveOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class ArweaveNativeCqlTests
{
    // The disposable gateway is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task SavedHolonsAreReturnedByNativeIdentityCql()
    {
        static string Required(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");
        var gateway = Required("OASIS_ARWEAVE_GATEWAY");
        Assert.IsTrue(new Uri(gateway).IsLoopback, "Only the owned loopback gateway is used.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var provider = new ArweaveOASIS(File.ReadAllText(Required("OASIS_ARWEAVE_ASYNC_WALLET_FILE")), gateway,
            Required("OASIS_ARWEAVE_SDK_BRIDGE"), "node", mineAfterPost: true);
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, deadline.Token);
    }
}
