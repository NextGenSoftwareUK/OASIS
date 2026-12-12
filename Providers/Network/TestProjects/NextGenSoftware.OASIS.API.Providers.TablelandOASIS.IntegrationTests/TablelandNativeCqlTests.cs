using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.TablelandOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class TablelandNativeCqlTests
{
    private static string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");

    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task NativeCqlReturnsSavedPublicHolons()
    {
        // Hardhat's publicly documented development account #3; it holds value only on the local chain 31337.
        var connection = new TablelandConnection(new Uri("http://127.0.0.1:8545"), new Uri("http://127.0.0.1:8080/"),
            "0xe7f1725E7734CE288F8367e1Bb143E90bb3F0512", 31337, "0x7c852118294e51e653712a81e05800f419141751be58f605c371e15141b007a6");
        var table = await TablelandKeyValueBackend.CreateTableAsync(connection, "oasis_cql");
        var provider = new TablelandOASIS(connection, table, RandomNumberGenerator.GetBytes(32));
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, CancellationToken.None);
    }
}
