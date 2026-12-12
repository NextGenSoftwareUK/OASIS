using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.TursoOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class TursoNativeCqlTests
{
    // The real backend is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("CosmicNativeCql")]
    public async Task SavedHolonsAreReturnedByNativeIdentityCql()
    {
        static string Required(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        // The shipped sandbox source reads http://turso:8080; CI maps that host name to the same container.
        const string token = "cosmic-fixture-token";
        var writer = new TursoOASIS("http://127.0.0.1:8080", token);
        await NativeStorageCqlConformance.RunAsync(writer,
            ids => (NextGenSoftware.OASIS.API.Core.Interfaces.ICosmicQueryStorageProvider)TursoOASIS.ForOwnedSandboxQueries(token,
                string.Join(",", ids.Select(id => id.ToString("D")))), Console.Out, deadline.Token);
    }
}
