using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.AztecOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class AztecNativeCqlTests
{
    private static string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");

    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task NativeCqlReturnsSavedPublicHolons()
    {
        var provider = new AztecOASIS(Env("OASIS_AZTEC_NODE_URL"), network: "local-network", storageContract: Env("OASIS_AZTEC_STORAGE_CONTRACT"),
            storageSecret: Env("OASIS_AZTEC_STORAGE_SECRET"), storageSalt: Env("OASIS_AZTEC_STORAGE_SALT"),
            storageSigningKey: Env("OASIS_AZTEC_STORAGE_SIGNING_KEY"), kuboApi: Env("OASIS_AZTEC_KUBO"),
            encryptionKey: Convert.FromBase64String(Env("OASIS_AZTEC_STORAGE_KEY")));
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, CancellationToken.None);
    }
}
