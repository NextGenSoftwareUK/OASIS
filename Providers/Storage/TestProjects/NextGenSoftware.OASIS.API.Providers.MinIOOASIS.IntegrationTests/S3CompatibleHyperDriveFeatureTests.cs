using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.MinIOOASIS.IntegrationTests;

/// <summary>
/// HyperDrive auto replication, load balancing and failover for the S3-family providers that are not MinIO itself, each
/// through its shipping S3 client against a real MinIO server in its own empty bucket. AWS S3 and Tigris report mode
/// "compatible" (S3 protocol on MinIO, not the hosted service); ThreeFold's QSS gateway is MinIO-based and reports "native".
/// </summary>
[TestClass, DoNotParallelize]
public class S3CompatibleHyperDriveFeatureTests
{
    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Missing {name}.");

    private static AmazonS3Client Client() => new(new BasicAWSCredentials(Required("MINIO_ACCESS_KEY"), Required("MINIO_SECRET_KEY")),
        new AmazonS3Config { ServiceURL = Required("OASIS_MINIO_CONFORMANCE_ENDPOINT"), ForcePathStyle = true, AuthenticationRegion = "us-east-1", MaxErrorRetry = 0 });

    private static async Task Run(string bucket, ProviderType type, string mode, Func<IOASISStorageProvider> create)
    {
        if (Environment.GetEnvironmentVariable("OASIS_MINIO_STORAGE_CONFORMANCE") != "1")
            Assert.Inconclusive("Explicit MinIO conformance opt-in required.");
        using var admin = Client();
        var before = await admin.ListObjectsV2Async(new ListObjectsV2Request { BucketName = bucket, MaxKeys = 1 });
        Assert.AreEqual(0, before.S3Objects.Count, "Dedicated bucket must be empty before dispatch.");
        var provider = create();
        try
        {
            var report = await HyperDriveFeatureConformance.RunAsync(provider, type, mode);
            Assert.IsTrue(report.Succeeded, $"{report.CurrentCase}: {report.FailureType} {report.FailureContract}");
        }
        finally { (provider as IDisposable)?.Dispose(); }
    }

    [TestMethod, TestCategory("HyperDriveFeatures")]
    public Task AwsS3() => Run("oasis-hd-awss3", ProviderType.AWSS3OASIS, "compatible", () =>
    {
        var key = Convert.FromBase64String(Required("OASIS_MINIO_CONFORMANCE_STORAGE_KEY"));
        return new global::NextGenSoftware.OASIS.API.Providers.AWSS3OASIS.AWSS3OASIS(Client(), "oasis-hd-awss3", () => key.ToArray());
    });

    [TestMethod, TestCategory("HyperDriveFeatures")]
    public Task Tigris() => Run("oasis-hd-tigris", ProviderType.TigrisOASIS, "compatible", () =>
        new global::NextGenSoftware.OASIS.API.Providers.TigrisOASIS.TigrisOASIS(Required("MINIO_ACCESS_KEY"), Required("MINIO_SECRET_KEY"),
            "oasis-hd-tigris", Required("OASIS_MINIO_CONFORMANCE_ENDPOINT")));

    [TestMethod, TestCategory("HyperDriveFeatures")]
    public Task ThreeFold() => Run("oasis-hd-threefold", ProviderType.ThreeFoldOASIS, "native", () =>
    {
        var key = Convert.FromBase64String(Required("OASIS_MINIO_CONFORMANCE_STORAGE_KEY"));
        return new global::NextGenSoftware.OASIS.API.Providers.ThreeFoldOASIS.ThreeFoldOASIS(Client(), "oasis-hd-threefold", () => key.ToArray(), "oasis/", ownsClient: true);
    });
}
