using NextGenSoftware.OASIS.Providers.TestHarnessSupport;
using Amazon.Runtime;
using Amazon.S3;
using NextGenSoftware.OASIS.API.Providers.AWSS3OASIS;
namespace NextGenSoftware.OASIS.API.Providers.AWSS3OASIS.TestHarness;

/// <summary>
/// Runs one real save, load and compare round trip of an avatar and a holon against a live backend.
/// Configure with AWSS3OASIS_SERVICEURL (an S3-compatible endpoint), AWSS3OASIS_ACCESSKEY, AWSS3OASIS_SECRETKEY, AWSS3OASIS_BUCKET and AWSS3OASIS_STORAGEKEY_HEX (64 hex characters).
/// </summary>
public static class Program
{
    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Set {name} for the disposable test backend.");

    public static async Task Main()
    {
        Console.WriteLine("AWSS3OASIS Test Harness");
        var key = Convert.FromHexString(Required("AWSS3OASIS_STORAGEKEY_HEX"));
        var client = new AmazonS3Client(new BasicAWSCredentials(Required("AWSS3OASIS_ACCESSKEY"), Required("AWSS3OASIS_SECRETKEY")),
            new AmazonS3Config { ServiceURL = Required("AWSS3OASIS_SERVICEURL"), ForcePathStyle = true, AuthenticationRegion = "us-east-1", MaxErrorRetry = 0 });
        await LocalChainRoundTrip.RoundTripAsync(new global::NextGenSoftware.OASIS.API.Providers.AWSS3OASIS.AWSS3OASIS(client, Required("AWSS3OASIS_BUCKET"), () => key, ownsClient: true));
    }
}
