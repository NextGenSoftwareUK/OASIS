using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.DaprOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class DaprNativeCqlTests
{
    // The real backend is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("CosmicNativeCql")]
    public async Task SavedHolonsAreReturnedByNativeIdentityCql()
    {
        static string Required(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        var token = Required("COSMIC_DAPR_NATIVE_TOKEN");
        var writer = new DaprOASIS("oasis-async", "http://127.0.0.1:15001", token);
        await NativeStorageCqlConformance.RunAsync(writer,
            ids => new DaprQuerySource("oasis-async", new Uri("http://127.0.0.1:15001"), token, ids[0]), Console.Out, deadline.Token);
    }
}
