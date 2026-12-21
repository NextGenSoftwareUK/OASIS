using NextGenSoftware.OASIS.Providers.TestHarnessSupport;

namespace NextGenSoftware.OASIS.API.Providers.DenoDeployOASIS.TestHarness;

/// <summary>
/// Runs one real save, load and compare round trip of an avatar and a holon against a live backend.
/// Configure with DENODEPLOYOASIS_CONNECTURL (a KV Connect URL, for example a self-hosted denokv server) and DENODEPLOYOASIS_ACCESSTOKEN.
/// </summary>
public static class Program
{
    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Set {name} for the disposable test backend.");

    public static async Task Main()
    {
        Console.WriteLine("DenoDeployOASIS Test Harness");
        await LocalChainRoundTrip.RoundTripAsync(new global::NextGenSoftware.OASIS.API.Providers.DenoDeployOASIS.DenoDeployOASIS(new Uri(Required("DENODEPLOYOASIS_CONNECTURL")), Required("DENODEPLOYOASIS_ACCESSTOKEN")));
    }
}
