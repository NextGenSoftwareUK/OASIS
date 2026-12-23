using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.MinIOOASIS.IntegrationTests;

// This is compatible-service evidence, never hosted AWS acceptance.
[TestClass, DoNotParallelize]
public class MinIOOASISIntegrationTests
{
    [DataTestMethod, DataRow(false), DataRow(true), TestCategory("NativeEngineFixture")]
    public async Task SharedMinioStorageInterface(bool synchronous)
    {
        if (Environment.GetEnvironmentVariable("OASIS_MINIO_STORAGE_CONFORMANCE") != "1")
            Assert.Fail("Explicit retained MinIO conformance opt-in required. Set the opt-in and run the NativeEngineFixture category.");
        static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value : throw new InvalidOperationException($"Missing {name}.");
        var endpoint = Required("OASIS_MINIO_CONFORMANCE_ENDPOINT");
        var uri = new Uri(endpoint);
        Assert.IsTrue(uri.Scheme == "http" && uri.Host == "127.0.0.1" && uri.AbsolutePath == "/"
            && uri.UserInfo == "" && uri.Query == "" && uri.Fragment == "", "Explicit loopback service only.");
        var bucket = Required("OASIS_MINIO_CONFORMANCE_BUCKET");
        var key = Convert.FromBase64String(Required("OASIS_MINIO_CONFORMANCE_STORAGE_KEY"));
        Assert.AreEqual(32, key.Length, "Reuse one protected 32-byte storage key.");
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "Scripts", "TestHosts"))) root = root.Parent;
        Assert.IsNotNull(root);
        var directory = Path.Combine(root.FullName, "TestResults", "ProviderConformanceCurrent", "MinIOOASIS", synchronous ? "sync" : "async");
        Directory.CreateDirectory(directory);
        using var lease = new FileStream(Path.Combine(directory, "environment.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var path = Path.Combine(directory, "report.json");
        Assert.IsFalse(File.Exists(path) || File.Exists(path + ".next"), "Preserve prior reports before another run.");
        var checkpoint = new AtomicConformanceCheckpoint<CoreStorageConformance.Report>(path);
        using var client = new AmazonS3Client(new BasicAWSCredentials(Required("MINIO_ACCESS_KEY"), Required("MINIO_SECRET_KEY")),
            new AmazonS3Config { ServiceURL = endpoint, ForcePathStyle = true, AuthenticationRegion = "us-east-1", MaxErrorRetry = 0 });
        // Both modes own the same dedicated bucket sequentially. Refuse an occupied
        // bucket rather than deleting unknown records or adopting someone else's data.
        var before = await client.ListObjectsV2Async(new ListObjectsV2Request { BucketName = bucket, MaxKeys = 1 });
        Assert.AreEqual(System.Net.HttpStatusCode.OK, before.HttpStatusCode);
        Assert.AreEqual(0, before.S3Objects?.Count ?? 0, "Dedicated bucket must be empty before dispatch.");
        Assert.IsFalse(before.IsTruncated);
        using var provider = new NextGenSoftware.OASIS.API.Providers.MinIOOASIS.MinIOOASIS(client, bucket, () => key, "oasis-conformance/");
        var report = await CoreStorageConformance.RunAsync(provider, "MinIOOASIS", "native", synchronous, checkpoint.WriteAsync, cleanupSoftDeletedFixture: (id, sync) => sync ? Task.FromResult(provider.DeleteHolonSoft(id, false)) : provider.DeleteHolonSoftAsync(id, false), expectedDefaultDeletion: "soft");
        Assert.IsTrue(report.Succeeded, report.CurrentCase + ": " + report.FailureType);
        await AssertNothingLiveThenEmptyAsync(client, bucket);
        var hyperDrive = await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native", async id => { var purged = await provider.DeleteHolonSoftAsync(id, false); if (purged.IsError || !purged.Result) System.Console.WriteLine($"HYPERDRIVE_CLEANUP|purge {id}|{purged.Message}"); });
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
        // The synchronous mode starts from the same bucket.
        await AssertNothingLiveThenEmptyAsync(client, bucket);
    }

    /// <summary>
    /// A conditional delete leaves a tombstone object, so successful fixture cleanup leaves only tombstones. Anything
    /// else is a record that survived; the tombstones are then removed from this dedicated bucket.
    /// </summary>
    private static async Task AssertNothingLiveThenEmptyAsync(AmazonS3Client client, string bucket)
    {
        var after = await client.ListObjectsV2Async(new ListObjectsV2Request { BucketName = bucket });
        Assert.AreEqual(System.Net.HttpStatusCode.OK, after.HttpStatusCode);
        Assert.IsFalse(after.IsTruncated == true);
        foreach (var item in after.S3Objects ?? new())
        {
            using (var found = await client.GetObjectAsync(bucket, item.Key))
            using (var reader = new StreamReader(found.ResponseStream))
                Assert.IsTrue(NextGenSoftware.OASIS.Providers.Shared.S3.S3ObjectBackend.IsTombstone(await reader.ReadToEndAsync()),
                    "Successful fixture cleanup must leave no live record: " + item.Key);
            await client.DeleteObjectAsync(bucket, item.Key);
        }
    }
}
