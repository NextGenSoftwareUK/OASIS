using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Threading.Tasks;
using Amazon.S3;
using NextGenSoftware.OASIS.Providers.Shared.S3;

namespace NextGenSoftware.OASIS.Providers.Shared.S3.UnitTests
{
    [TestClass]
    public class S3ObjectBackendGuardTests
    {
        // Every refusal here happens before a request leaves the process.
        private static AmazonS3Client Client(int retries = 0) => new AmazonS3Client("key", "secret",
            new AmazonS3Config { ServiceURL = "http://127.0.0.1:1", ForcePathStyle = true, MaxErrorRetry = retries });

        [TestMethod]
        public void Constructor_RequiresAClient()
            => Assert.ThrowsException<ArgumentNullException>(() => new S3ObjectBackend(null, "bucket"));

        [TestMethod]
        public void Constructor_RequiresABucket()
            => Assert.ThrowsException<ArgumentException>(() => new S3ObjectBackend(Client(), " "));

        [TestMethod]
        public void Constructor_RefusesAClientThatRetries()
            => Assert.ThrowsException<ArgumentException>(() => new S3ObjectBackend(Client(retries: 2), "bucket"));

        [TestMethod]
        public void Constructor_RefusesAnUnsafePrefix()
        {
            Assert.ThrowsException<ArgumentException>(() => new S3ObjectBackend(Client(), "bucket", "no-slash"));
            Assert.ThrowsException<ArgumentException>(() => new S3ObjectBackend(Client(), "bucket", "a/../"));
        }

        [TestMethod]
        public void IsTombstone_AcceptsOnlyTheMarkerFollowedByAHexIdentifier()
        {
            var tombstone = "oasis-tombstone/v1:" + Guid.NewGuid().ToString("N");
            Assert.AreEqual(S3ObjectBackend.TombstoneLength, tombstone.Length);
            Assert.IsTrue(S3ObjectBackend.IsTombstone(tombstone));
            Assert.IsFalse(S3ObjectBackend.IsTombstone(tombstone + "0"));
            Assert.IsFalse(S3ObjectBackend.IsTombstone("oasis-tombstone/v1:" + new string('z', 32)));
            Assert.IsFalse(S3ObjectBackend.IsTombstone(null));
        }

        [TestMethod]
        public async Task Read_RefusesAKeyOverTheNativeLimit()
            => await Assert.ThrowsExceptionAsync<ArgumentException>(() => new S3ObjectBackend(Client(), "bucket").GetAsync(new string('k', 1025)));
    }
}
