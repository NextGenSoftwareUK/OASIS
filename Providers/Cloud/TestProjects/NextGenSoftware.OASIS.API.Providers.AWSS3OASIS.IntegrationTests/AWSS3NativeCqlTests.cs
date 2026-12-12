using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.AWSS3OASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class AWSS3NativeCqlTests
{
    // The real backend is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("CosmicNativeCql")]
    public async Task SavedHolonsAreReturnedByNativeIdentityCql()
    {
        static string Required(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        var url = Required("COSMIC_AWSS3_NATIVE_URL");
        var key = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        var client = new Amazon.S3.AmazonS3Client(Required("AWS_ACCESS_KEY_ID"), Required("AWS_SECRET_ACCESS_KEY"),
            new Amazon.S3.AmazonS3Config { ServiceURL = url, ForcePathStyle = true, AuthenticationRegion = "us-east-1", MaxErrorRetry = 0 });
        var provider = new AWSS3OASIS(client, "cosmic-cql", () => (byte[])key.Clone());
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, deadline.Token);
    }
}
