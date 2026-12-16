using System;
using System.Threading;
using System.Threading.Tasks;
using Amazon.Runtime;
using Amazon.S3;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.Shared.S3;

namespace NextGenSoftware.OASIS.Providers.Shared.S3.UnitTests
{
    /// <summary>
    /// S3ObjectBackend argument, prefix and key contract checked before any request is made, with a real SDK client that
    /// never connects. Object behaviour against a real S3 engine is covered by the MinIO harness jobs in CI. Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class S3ObjectBackendContractTests
    {
        private static AmazonS3Client Client(int retries = 0) => new AmazonS3Client(new BasicAWSCredentials("k", "s"),
            new AmazonS3Config { ServiceURL = "http://127.0.0.1:1", ForcePathStyle = true, MaxErrorRetry = retries, AuthenticationRegion = "us-east-1" });

        [TestMethod]
        public void Constructor_RejectsMissingClientBucketAndPrefixArguments()
        {
            using var client = Client();
            Assert.ThrowsException<ArgumentNullException>(() => new S3ObjectBackend(null, "b"));
            Assert.ThrowsException<ArgumentException>(() => new S3ObjectBackend(client, " "));
            Assert.ThrowsException<ArgumentNullException>(() => new S3ObjectBackend(client, "b", null));
            Assert.ThrowsException<ArgumentNullException>(() => new S3ObjectBackend(client, "b", "", null));
            Assert.ThrowsException<ArgumentException>(() => new S3ObjectBackend(client, "b", "", new[] { " " }));
        }

        [TestMethod]
        public void Constructor_RefusesSdkRetriesBecauseUncertainWritesMustNotReplay()
        {
            using var client = Client(retries: 2);
            var error = Assert.ThrowsException<ArgumentException>(() => new S3ObjectBackend(client, "b"));
            StringAssert.Contains(error.Message, "MaxErrorRetry=0");
        }

        [TestMethod]
        public void Constructor_RequiresATrailingSlashAndNoNavigationSegments()
        {
            using var client = Client();
            Assert.ThrowsException<ArgumentException>(() => new S3ObjectBackend(client, "b", "oasis"));
            Assert.ThrowsException<ArgumentException>(() => new S3ObjectBackend(client, "b", "a/../b/"));
            Assert.ThrowsException<ArgumentException>(() => new S3ObjectBackend(client, "b", "./a/"));
            Assert.IsNotNull(new S3ObjectBackend(client, "b", "oasis/"));
            Assert.IsNotNull(new S3ObjectBackend(client, "b"));
        }

        [TestMethod]
        public async Task Operations_RejectBlankAndOversizedKeysBeforeAnyRequest()
        {
            using var client = Client();
            var backend = new S3ObjectBackend(client, "b", "p/");
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => backend.GetAsync(" "));
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => backend.PutAsync("", "v"));
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => backend.DeleteAsync("  "));
            await Assert.ThrowsExceptionAsync<ArgumentNullException>(() => backend.DeleteAsync(null));
            // 1024 bytes including the prefix: 1022 'a' plus the 2-byte prefix is allowed to be formed, one more is not.
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => backend.GetAsync(new string('a', 1023)));
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => backend.GetAsync(new string('é', 600)));
        }

        [TestMethod]
        public async Task Mutations_RequireARevisionWhereTheContractDemandsOne()
        {
            using var client = Client();
            var backend = new S3ObjectBackend(client, "b");
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => backend.ReplaceUnchangedAsync("k", "v", " "));
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => backend.DeleteUnchangedAsync("k", ""));
        }

        [TestMethod]
        public async Task CancelledToken_StopsBeforeAnyRequest()
        {
            using var client = Client();
            var backend = new S3ObjectBackend(client, "b");
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => backend.GetAsync("k", cancelled.Token));
            await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => backend.PutAsync("k", "v", cancelled.Token));
            await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => backend.DeleteAsync("k", cancelled.Token));
        }

        [TestMethod]
        public void ReconciliationException_CarriesTheObjectIdentity()
        {
            var cause = new InvalidOperationException("boom");
            var error = new S3MutationReconciliationException("bucket", "key", cause);
            Assert.AreEqual("bucket", error.BucketName);
            Assert.AreEqual("key", error.ObjectName);
            Assert.AreEqual(string.Empty, error.OriginalTransactionId);
            Assert.AreSame(cause, error.InnerException);
        }
    }
}
