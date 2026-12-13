using System.Text.Json;
using Amazon.Runtime;
using Amazon.S3;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.AWSS3OASIS.IntegrationTests;

[TestClass]
public sealed class AwsS3PublicObjectImportTests
{
    [TestMethod]
    [TestCategory("RequiresSetting")]
    public async Task ImportsPublicNoaaObjectsAndProjectsExactTypedMetadata()
    {
        const string bucket = "noaa-goes19";
        const string firstKey = "ABI-L2-CMIPF/2025/100/00/OR_ABI-L2-CMIPF-M6C01_G19_s20251000000208_e20251000009516_c20251000009586.nc";
        const string secondKey = "ABI-L2-CMIPF/2025/100/00/OR_ABI-L2-CMIPF-M6C01_G19_s20251000010208_e20251000019516_c20251000019585.nc";
        const string thirdKey = "ABI-L2-CMIPF/2025/100/00/OR_ABI-L2-CMIPF-M6C01_G19_s20251000020208_e20251000029516_c20251000029577.nc";
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var token = deadline.Token;
        using var unusedSignedClient = new AmazonS3Client(new AnonymousAWSCredentials(), new AmazonS3Config
        {
            RegionEndpoint = Amazon.RegionEndpoint.USEast1,
            MaxErrorRetry = 0
        });
        using var provider = new AWSS3OASIS(unusedSignedClient, "oasis",
            () => throw new InvalidOperationException("The anonymous profile must not use an OASIS key."));
        INativeDataQueryProvider reader = provider;
        var connection = Connection(thirdKey, firstKey, secondKey);
        Assert.AreEqual("s3://s3.us-east-1.amazonaws.com", reader.DescribeVirtualQueryConnection(connection));

        var sources = await reader.ListNativeDataSourcesAsync(connection, token);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(bucket, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(bucket, null, 1, connection, token);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var row = first.Result.Records.Single();
        Assert.AreEqual(firstKey, row.NativeKey);
        Assert.AreEqual(26793462L, row.Fields["size"]);
        Assert.IsTrue(row.Fields["lastModified"] is DateTime { Kind: DateTimeKind.Utc });
        Assert.IsTrue(row.Fields["etag"] is string { Length: > 0 });

        var remainder = await reader.ReadNativeRecordsAsync(bucket, first.Result.ContinuationToken, 2, connection, token);
        Assert.IsFalse(remainder.IsError, remainder.Message);
        CollectionAssert.AreEqual(new[] { secondKey, thirdKey }, remainder.Result.Records.Select(r => r.NativeKey).ToArray());
        Assert.IsNull(remainder.Result.ContinuationToken);

        var foreign = await reader.ReadNativeRecordsAsync(bucket, first.Result.ContinuationToken, 2, Connection(secondKey, thirdKey), token);
        Assert.IsTrue(foreign.IsError, "A cursor from a different exact selection must be rejected.");

        var projected = await reader.QueryNativeRecordsAsync(bucket, "size", 25143813L, ["size"], 1, connection, token);
        Assert.IsFalse(projected.IsError, projected.Message);
        var match = projected.Result.Single();
        Assert.AreEqual(secondKey, match.NativeKey);
        Assert.AreEqual(25143813L, match.Fields["size"]);
        Assert.AreEqual(1, match.Fields.Count);

        var wrongType = await reader.QueryNativeRecordsAsync(bucket, "size", "25143813", ["size"], 1, connection, token);
        Assert.IsFalse(wrongType.IsError, wrongType.Message);
        Assert.AreEqual(0, wrongType.Result.Count);

        static NativeConnection Connection(params string[] keys) => new()
        {
            ["publicBucket"] = "noaa-goes19",
            ["publicRegion"] = "us-east-1",
            ["publicObjectKeys"] = JsonSerializer.Serialize(keys)
        };
    }
}
