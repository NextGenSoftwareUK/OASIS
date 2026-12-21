using System.Security.Cryptography;
using NextGenSoftware.OASIS.Providers.TestHarnessSupport;

namespace NextGenSoftware.OASIS.API.Providers.SignProtocolOASIS.TestHarness;

/// <summary>
/// Runs one real save, load and compare round trip of an avatar and a holon against a live backend.
/// Configure with OASIS_SIGN_RPC, OASIS_SIGN_CHAIN_ID, OASIS_SIGN_SP_ADDRESS and OASIS_SIGN_ASYNC_KEY (Scripts/CI/chains/signprotocol.sh); the harness registers a fresh storage schema first.
/// </summary>
public static class Program
{
    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Set {name} for the disposable test backend.");

    public static async Task Main()
    {
        Console.WriteLine("SignProtocolOASIS Test Harness");
        var chainId = long.Parse(Required("OASIS_SIGN_CHAIN_ID"));
        var unbound = new global::NextGenSoftware.OASIS.API.Providers.SignProtocolOASIS.SignProtocolConnection(new Uri(Required("OASIS_SIGN_RPC")), chainId, Required("OASIS_SIGN_SP_ADDRESS"), Required("OASIS_SIGN_ASYNC_KEY"), 0, 0);
        var schema = await global::NextGenSoftware.OASIS.API.Providers.SignProtocolOASIS.SignProtocolKeyValueBackend.RegisterSchemaAsync(unbound);
        var connection = new global::NextGenSoftware.OASIS.API.Providers.SignProtocolOASIS.SignProtocolConnection(unbound.RpcUrl, chainId, unbound.SpAddress, Required("OASIS_SIGN_ASYNC_KEY"), schema.SchemaId, schema.RegisteredBlock);
        await LocalChainRoundTrip.RoundTripAsync(new global::NextGenSoftware.OASIS.API.Providers.SignProtocolOASIS.SignProtocolOASIS(connection, RandomNumberGenerator.GetBytes(32)));
    }
}
