using NextGenSoftware.OASIS.Providers.TestHarnessSupport;
using NextGenSoftware.OASIS.API.Providers.NileOASIS;
namespace NextGenSoftware.OASIS.API.Providers.NileOASIS.TestHarness;

/// <summary>
/// Runs one real save, load and compare round trip of an avatar and a holon against a live backend.
/// Configure with NILEOASIS_CONNECTIONSTRING (a Postgres database of its own).
/// </summary>
public static class Program
{
    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Set {name} for the disposable test backend.");

    public static async Task Main()
    {
        Console.WriteLine("NileOASIS Test Harness");
        await LocalChainRoundTrip.RoundTripAsync(new global::NextGenSoftware.OASIS.API.Providers.NileOASIS.NileOASIS(Required("NILEOASIS_CONNECTIONSTRING")));
    }
}
