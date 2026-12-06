using S3Provider = NextGenSoftware.OASIS.API.Providers.AWSS3OASIS.AWSS3OASIS;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.AWSS3OASIS.UnitTests;

[TestClass]
public class AWSS3OASISUnitTests
{
    [TestMethod]
    public void Constructor_registers_the_provider_identity()
    {
        using var client = new AmazonS3Client(new AnonymousAWSCredentials(), new AmazonS3Config { RegionEndpoint = RegionEndpoint.USEast1, MaxErrorRetry = 0 });
        var provider = new S3Provider(client, "bucket", () => new byte[32]);
        Assert.AreEqual(ProviderType.AWSS3OASIS, provider.ProviderType.Value);
        Assert.AreEqual("AWSS3OASIS", provider.ProviderName);
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
