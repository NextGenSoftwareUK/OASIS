using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.ConvexOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class ConvexNativeCqlTests
{
    private static string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");

    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task NativeCqlReturnsSavedPublicHolons()
    {
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        var key = Convert.FromBase64String(Env("OASIS_CONVEX_CONFORMANCE_STORAGE_KEY"));
        using var provider = new ConvexOASIS(Env("OASIS_CONVEX_CONFORMANCE_URL"), Env("OASIS_CONVEX_CONFORMANCE_ADMIN_KEY"), http, () => key.ToArray());
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, CancellationToken.None);
    }
}
