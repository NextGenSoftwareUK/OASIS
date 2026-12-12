using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.DruidOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class DruidNativeCqlTests
{
    // The real backend is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("CosmicNativeCql")]
    public async Task SavedHolonsAreReturnedByNativeIdentityCql()
    {
        static string Required(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(900));
        // The shipped sandbox source reads http://druid:8888; CI maps that host name to the same server.
        var writer = new DruidOASIS(Required("COSMIC_DRUID_NATIVE_URL"), "oasis_sandbox");
        await NativeStorageCqlConformance.RunAsync(writer,
            ids => (NextGenSoftware.OASIS.API.Core.Interfaces.ICosmicQueryStorageProvider)DruidOASIS.ForOwnedSandboxQueries(
                string.Join(",", ids.Select(id => id.ToString("D")))), Console.Out, deadline.Token);
    }
}
