using NextGenSoftware.OASIS.Providers.TestHarnessSupport;
using Oci.Common;
using Oci.Common.Auth;
using Oci.ObjectstorageService;

namespace NextGenSoftware.OASIS.API.Providers.OracleObjectStorageOASIS.TestHarness;

/// <summary>
/// Runs one real save, load and compare round trip against a real OCI bucket (an Oracle Cloud account is required).
/// Configure with OASIS_OCI_CONFIG_FILE (an OCI config file path), OASIS_OCI_PROFILE (default DEFAULT), OASIS_OCI_NAMESPACE,
/// OASIS_OCI_BUCKET (an existing bucket reserved for tests) and OASIS_OCI_STORAGEKEY_HEX (64 hex characters).
/// Exit codes: 0 pass, 1 failed round trip, 2 missing environment variable.
/// </summary>
public static class Program
{
    public static async Task<int> Main()
    {
        Console.WriteLine("OracleObjectStorageOASIS Test Harness");
        string[] names = { "OASIS_OCI_CONFIG_FILE", "OASIS_OCI_NAMESPACE", "OASIS_OCI_BUCKET", "OASIS_OCI_STORAGEKEY_HEX" };
        var missing = names.Where(n => string.IsNullOrEmpty(Environment.GetEnvironmentVariable(n))).ToArray();
        if (missing.Length > 0) { Console.Error.WriteLine("Missing: " + string.Join(", ", missing)); return 2; }
        try
        {
            var auth = new ConfigFileAuthenticationDetailsProvider(Environment.GetEnvironmentVariable("OASIS_OCI_CONFIG_FILE"),
                Environment.GetEnvironmentVariable("OASIS_OCI_PROFILE") ?? "DEFAULT");
            var key = Convert.FromHexString(Environment.GetEnvironmentVariable("OASIS_OCI_STORAGEKEY_HEX")!);
            var provider = new OracleObjectStorageOASIS(new ObjectStorageClient(auth), Environment.GetEnvironmentVariable("OASIS_OCI_NAMESPACE")!,
                Environment.GetEnvironmentVariable("OASIS_OCI_BUCKET")!, () => key, ownsClient: true);
            await LocalChainRoundTrip.RoundTripAsync(provider);
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
