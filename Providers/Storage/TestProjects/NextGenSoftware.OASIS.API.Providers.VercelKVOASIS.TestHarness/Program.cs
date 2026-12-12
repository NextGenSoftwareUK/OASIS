using NextGenSoftware.OASIS.Providers.TestHarnessSupport;
using NextGenSoftware.OASIS.API.Providers.VercelKVOASIS;
namespace NextGenSoftware.OASIS.API.Providers.VercelKVOASIS.TestHarness;

/// <summary>
/// Runs one real save, load and compare round trip of an avatar and a holon against a live backend.
/// Configure with VERCELKVOASIS_RESTAPIURL and VERCELKVOASIS_RESTAPITOKEN (the Upstash REST protocol Vercel KV speaks).
/// </summary>
public static class Program
{
    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Set {name} for the disposable test backend.");

    public static async Task Main()
    {
        Console.WriteLine("VercelKVOASIS Test Harness");
        await LocalChainRoundTrip.RoundTripAsync(new global::NextGenSoftware.OASIS.API.Providers.VercelKVOASIS.VercelKVOASIS(Required("VERCELKVOASIS_RESTAPIURL"), Required("VERCELKVOASIS_RESTAPITOKEN")));
    }
}
