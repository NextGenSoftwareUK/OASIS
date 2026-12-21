using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.OnionOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class OnionNativeCqlTests
{
    private static string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");

    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task NativeCqlReturnsSavedPublicHolons()
    {
        var provider = new ONION_Protocol.OnionOASIS(Env("OASIS_ONION_ASYNC_SERVICE"), Env("OASIS_ONION_STORAGE_TOKEN"),
            RandomNumberGenerator.GetBytes(32), "127.0.0.1", int.Parse(Env("OASIS_ONION_SOCKS_PORT")));
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, CancellationToken.None);
    }
}
