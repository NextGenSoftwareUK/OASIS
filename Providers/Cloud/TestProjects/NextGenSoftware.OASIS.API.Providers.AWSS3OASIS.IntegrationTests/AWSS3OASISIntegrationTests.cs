using S3Provider = NextGenSoftware.OASIS.API.Providers.AWSS3OASIS.AWSS3OASIS;
using Amazon.S3;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.AWSS3OASIS.IntegrationTests;

/// <summary>Round-trips a holon through a real S3 bucket (AWS, or MinIO in CI via OASIS_AWSS3_SERVICE_URL). Required:
/// OASIS_AWSS3_BUCKET, OASIS_AWSS3_STORAGE_KEY (64 hex chars) and the standard AWS credential variables. Fails, never skips, when missing.</summary>
[TestClass]
public class AWSS3OASISIntegrationTests
{
    private static string Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : throw new AssertFailedException(name + " must be set: this integration test calls a real S3 bucket and is never skipped.");

    private static S3Provider NewProvider()
    {
        var config = new AmazonS3Config { MaxErrorRetry = 0 };
        if (Environment.GetEnvironmentVariable("OASIS_AWSS3_SERVICE_URL") is { Length: > 0 } url) { config.ServiceURL = url; config.ForcePathStyle = true; }
        var key = Convert.FromHexString(Env("OASIS_AWSS3_STORAGE_KEY"));
        return new S3Provider(new AmazonS3Client(config), Env("OASIS_AWSS3_BUCKET"), () => key, ownsClient: true);
    }

    [TestMethod, TestCategory("Integration")]
    public async Task Holon_round_trip()
    {
        var provider = NewProvider();
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        try
        {
            var holon = new Holon { Id = Guid.NewGuid(), Name = "oasis-it-" + Guid.NewGuid().ToString("N"), HolonType = HolonType.Holon };
            var saved = await provider.SaveHolonAsync(holon);
            Assert.IsFalse(saved.IsError, saved.Message);
            var loaded = await provider.LoadHolonAsync(holon.Id);
            Assert.IsFalse(loaded.IsError, loaded.Message);
            Assert.AreEqual(holon.Id, loaded.Result.Id);
            var deleted = await provider.DeleteHolonAsync(holon.Id);
            Assert.IsFalse(deleted.IsError, deleted.Message);
        }
        finally { await provider.DeActivateProviderAsync(); }
    }
}
