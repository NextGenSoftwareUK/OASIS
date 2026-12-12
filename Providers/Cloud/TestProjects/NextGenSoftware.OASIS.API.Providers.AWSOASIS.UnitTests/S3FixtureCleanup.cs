using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.Shared.S3;

namespace NextGenSoftware.OASIS.API.Providers.AWSOASIS.UnitTests;

internal static class S3FixtureCleanup
{
    /// <summary>
    /// A conditional delete leaves a tombstone object, so successful fixture cleanup leaves only tombstones. Anything
    /// else is a record that survived; the tombstones are then removed from this dedicated bucket.
    /// </summary>
    public static async Task AssertNothingLiveThenEmptyAsync(IAmazonS3 client, string bucket)
    {
        var after = await client.ListObjectsV2Async(new ListObjectsV2Request { BucketName = bucket });
        Assert.AreEqual(System.Net.HttpStatusCode.OK, after.HttpStatusCode);
        Assert.IsFalse(after.IsTruncated == true);
        foreach (var item in after.S3Objects ?? new())
        {
            using (var found = await client.GetObjectAsync(bucket, item.Key))
            using (var reader = new StreamReader(found.ResponseStream))
                Assert.IsTrue(S3ObjectBackend.IsTombstone(await reader.ReadToEndAsync()),
                    "Successful fixture cleanup must leave no live record: " + item.Key);
            await client.DeleteObjectAsync(bucket, item.Key);
        }
    }
}
