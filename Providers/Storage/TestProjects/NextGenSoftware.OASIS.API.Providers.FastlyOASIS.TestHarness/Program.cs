using System.Security.Cryptography;
using NextGenSoftware.OASIS.Providers.TestHarnessSupport;

namespace NextGenSoftware.OASIS.API.Providers.FastlyOASIS.TestHarness;

/// <summary>
/// Runs one real save, load and compare round trip of an avatar and a holon against a live backend.
/// Configure with FASTLYOASIS_SERVICEURL (the OASIS KV Compute service, for example on Viceroy) and FASTLYOASIS_SERVICETOKEN (Scripts/CI/chains/fastly.sh).
/// </summary>
public static class Program
{
    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Set {name} for the disposable test backend.");

    public static async Task Main()
    {
        Console.WriteLine("FastlyOASIS Test Harness");
        await LocalChainRoundTrip.RoundTripAsync(new global::NextGenSoftware.OASIS.API.Providers.FastlyOASIS.FastlyOASIS(new Uri(Required("FASTLYOASIS_SERVICEURL")), Required("FASTLYOASIS_SERVICETOKEN")));
    }
}
