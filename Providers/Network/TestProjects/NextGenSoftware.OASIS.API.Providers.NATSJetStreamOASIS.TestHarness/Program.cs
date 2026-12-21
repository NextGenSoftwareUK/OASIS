using NextGenSoftware.OASIS.Providers.TestHarnessSupport;
using NextGenSoftware.OASIS.API.Providers.NATSJetStreamOASIS;
namespace NextGenSoftware.OASIS.API.Providers.NATSJetStreamOASIS.TestHarness;

/// <summary>
/// Runs one real save, load and compare round trip of an avatar and a holon against a live backend.
/// Configure with NATSJETSTREAMOASIS_URL and NATSJETSTREAMOASIS_BUCKET (a JetStream-enabled server).
/// </summary>
public static class Program
{
    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Set {name} for the disposable test backend.");

    public static async Task Main()
    {
        Console.WriteLine("NATSJetStreamOASIS Test Harness");
        await LocalChainRoundTrip.RoundTripAsync(new global::NextGenSoftware.OASIS.API.Providers.NATSJetStreamOASIS.NATSJetStreamOASIS(Required("NATSJETSTREAMOASIS_URL"), Required("NATSJETSTREAMOASIS_BUCKET")));
    }
}
