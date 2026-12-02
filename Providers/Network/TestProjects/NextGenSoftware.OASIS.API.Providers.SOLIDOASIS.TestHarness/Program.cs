using NextGenSoftware.OASIS.API.Providers.SOLIDOASIS;
using NextGenSoftware.OASIS.Providers.TestHarnessSupport;

// With OASIS_SOLID_POD_URL set (a Community Solid Server pod root, see Scripts/CI/chains/solid.sh) the harness runs one real
// save and load round trip of an avatar and a holon, encrypted with a fresh storage key, and prints PASS or FAIL per step.
// OASIS_SOLID_AUTH_TOKEN is optional (a bearer token for a private pod).
var pod = Environment.GetEnvironmentVariable("OASIS_SOLID_POD_URL");

if (string.IsNullOrWhiteSpace(pod))
{
    Console.WriteLine("Set OASIS_SOLID_POD_URL to a Solid pod root (a local Community Solid Server is enough) and try again.");
    return 2;
}

var key = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
using var provider = new SOLIDOASIS(pod, Environment.GetEnvironmentVariable("OASIS_SOLID_AUTH_TOKEN") ?? string.Empty, key);
await LocalChainRoundTrip.RoundTripAsync(provider);
return 0;
