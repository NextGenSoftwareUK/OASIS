using System;
using Amazon.Runtime;
using Amazon.S3;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.AWSS3OASIS.UnitTests
{
    /// <summary>AWSS3OASIS identity and construction contract with a real SDK client that never connects. Signed: Tess (Claude).</summary>
    [TestClass]
    public class AWSS3OASISContractTests
    {
        private static AmazonS3Client Client(int retries = 0) => new AmazonS3Client(new BasicAWSCredentials("k", "s"),
            new AmazonS3Config { ServiceURL = "http://127.0.0.1:1", ForcePathStyle = true, MaxErrorRetry = retries, AuthenticationRegion = "us-east-1" });

        [TestMethod]
        public void Provider_ReportsItsOwnIdentity()
        {
            using var client = Client();
            var provider = new global::NextGenSoftware.OASIS.API.Providers.AWSS3OASIS.AWSS3OASIS(client, "bucket", () => new byte[32]);
            Assert.AreEqual("AWSS3OASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.AWSS3OASIS, provider.ProviderType.Value);
            Assert.IsFalse(provider.IsProviderActivated);
        }

        [TestMethod]
        public void Constructor_RefusesSdkRetriesAndMissingClientOrBucket()
        {
            using var retrying = Client(2);
            Assert.ThrowsException<ArgumentException>(() => new global::NextGenSoftware.OASIS.API.Providers.AWSS3OASIS.AWSS3OASIS(retrying, "bucket", () => new byte[32]));
            using var client = Client();
            Assert.ThrowsException<ArgumentException>(() => new global::NextGenSoftware.OASIS.API.Providers.AWSS3OASIS.AWSS3OASIS(client, " ", () => new byte[32]));
            Assert.ThrowsException<ArgumentNullException>(() => new global::NextGenSoftware.OASIS.API.Providers.AWSS3OASIS.AWSS3OASIS(null, "bucket", () => new byte[32]));
        }
    }
}
