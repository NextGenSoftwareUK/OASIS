using NextGenSoftware.OASIS.Providers.TestHarnessSupport;
using NextGenSoftware.OASIS.API.Providers.TigrisOASIS;
namespace NextGenSoftware.OASIS.API.Providers.TigrisOASIS.TestHarness;

/// <summary>
/// Runs one real save, load and compare round trip of an avatar and a holon against a live backend.
/// Configure with TIGRISOASIS_ENDPOINT, TIGRISOASIS_ACCESSKEY, TIGRISOASIS_SECRETKEY and TIGRISOASIS_BUCKET.
/// </summary>
public static class Program
{
    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Set {name} for the disposable test backend.");

    public static async Task Main()
    {
        Console.WriteLine("TigrisOASIS Test Harness");
        await LocalChainRoundTrip.RoundTripAsync(new global::NextGenSoftware.OASIS.API.Providers.TigrisOASIS.TigrisOASIS(Required("TIGRISOASIS_ACCESSKEY"), Required("TIGRISOASIS_SECRETKEY"),
            Required("TIGRISOASIS_BUCKET"), Required("TIGRISOASIS_ENDPOINT")));
    }
}
