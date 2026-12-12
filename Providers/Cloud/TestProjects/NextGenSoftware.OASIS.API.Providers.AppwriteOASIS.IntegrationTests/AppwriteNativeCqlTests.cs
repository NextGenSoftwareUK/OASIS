using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.AppwriteOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class AppwriteNativeCqlTests
{
    private static string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");

    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task NativeCqlReturnsSavedPublicHolons()
    {
        var endpoint = new Uri(Env("OASIS_APPWRITE_ENDPOINT"));
        Assert.IsTrue(endpoint.IsLoopback, "Only a loopback Appwrite fixture is used.");
        var provider = new AppwriteOASIS(endpoint.ToString(), Env("OASIS_APPWRITE_PROJECT"), Env("OASIS_APPWRITE_KEY"),
            Env("OASIS_APPWRITE_DATABASE"), "oasis_async");
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, CancellationToken.None);
    }
}
