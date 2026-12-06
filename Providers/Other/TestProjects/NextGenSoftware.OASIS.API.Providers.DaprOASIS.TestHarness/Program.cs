using NextGenSoftware.OASIS.Providers.TestHarnessSupport;

namespace NextGenSoftware.OASIS.API.Providers.DaprOASIS.TestHarness;

/// <summary>
/// Runs one real save, load and compare round trip of an avatar and a holon against a live backend.
/// Configure with DAPROASIS_GRPCENDPOINT (a Dapr sidecar) and DAPROASIS_STORENAME (its state store component).
/// </summary>
public static class Program
{
    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Set {name} for the disposable test backend.");

    public static async Task Main()
    {
        Console.WriteLine("DaprOASIS Test Harness");
        await LocalChainRoundTrip.RoundTripAsync(new global::NextGenSoftware.OASIS.API.Providers.DaprOASIS.DaprOASIS(Required("DAPROASIS_STORENAME"), Required("DAPROASIS_GRPCENDPOINT")));
    }
}
