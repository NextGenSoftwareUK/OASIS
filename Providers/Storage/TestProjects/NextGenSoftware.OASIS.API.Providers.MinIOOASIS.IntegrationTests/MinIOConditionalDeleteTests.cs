using Amazon.Runtime;
using Amazon.S3;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.Providers.Shared.S3;

namespace NextGenSoftware.OASIS.API.Providers.MinIOOASIS.IntegrationTests;

/// <summary>A conditional delete must never destroy a newer value. MinIO ignores If-Match on DELETE.</summary>
[TestClass]
public class MinIOConditionalDeleteTests
{
    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException(name + " is required.");

    private string _prefix = "";

    private (AmazonS3Client Client, S3ObjectBackend Backend) Open()
    {
        var client = new AmazonS3Client(new BasicAWSCredentials(Required("MINIO_ACCESS_KEY"), Required("MINIO_SECRET_KEY")),
            new AmazonS3Config { ServiceURL = Required("OASIS_MINIO_CONFORMANCE_ENDPOINT"), ForcePathStyle = true, AuthenticationRegion = "us-east-1", MaxErrorRetry = 0 });
        _prefix = "conditional-delete/" + Guid.NewGuid().ToString("N") + "/";
        return (client, new S3ObjectBackend(client, Required("OASIS_MINIO_CONFORMANCE_BUCKET"), _prefix));
    }

    /// <summary>The conformance tests share this bucket and need it empty, tombstones included.</summary>
    [TestCleanup]
    public async Task RemoveOwnObjects()
    {
        if (_prefix.Length == 0) return;
        using var client = new AmazonS3Client(new BasicAWSCredentials(Required("MINIO_ACCESS_KEY"), Required("MINIO_SECRET_KEY")),
            new AmazonS3Config { ServiceURL = Required("OASIS_MINIO_CONFORMANCE_ENDPOINT"), ForcePathStyle = true, AuthenticationRegion = "us-east-1" });
        var bucket = Required("OASIS_MINIO_CONFORMANCE_BUCKET");
        var left = await client.ListObjectsV2Async(new Amazon.S3.Model.ListObjectsV2Request { BucketName = bucket, Prefix = _prefix });
        foreach (var item in left.S3Objects ?? new()) await client.DeleteObjectAsync(bucket, item.Key);
    }

    private static async Task<bool> Won(Func<Task> operation)
    {
        try { await operation(); return true; }
        catch (StorageLifecycleConflictException) { return false; }
    }

    [TestMethod]
    public async Task StaleDeleteConflictsAndTheNewerValueSurvives()
    {
        var (client, backend) = Open();
        using var _ = client;
        await backend.CreateOnlyAsync("key", "first");
        var stale = (await backend.ReadObservedAsync("key"))!.Revision;
        await backend.ReplaceUnchangedAsync("key", "second", stale);
        await Assert.ThrowsExceptionAsync<StorageLifecycleConflictException>(() => backend.DeleteUnchangedAsync("key", stale));
        Assert.AreEqual("second", await backend.GetAsync("key"));
    }

    [TestMethod]
    public async Task ConcurrentUpdateAndDeleteHaveExactlyOneWinner()
    {
        var (client, backend) = Open();
        using var _ = client;
        for (var round = 0; round < 25; round++)
        {
            var key = "race-" + round;
            await backend.CreateOnlyAsync(key, "first");
            var revision = (await backend.ReadObservedAsync(key))!.Revision;
            var update = Task.Run(() => Won(() => backend.ReplaceUnchangedAsync(key, "second", revision)));
            var delete = Task.Run(() => Won(() => backend.DeleteUnchangedAsync(key, revision)));
            var updated = await update;
            var deleted = await delete;
            Assert.IsTrue(updated ^ deleted, $"round {round}: update={updated}, delete={deleted}");
            Assert.AreEqual(updated ? "second" : null, await backend.GetAsync(key));
        }
    }

    [TestMethod]
    public async Task DeletedKeysAreAbsentFromReadsListsAndCountsAndCanBeRecreatedOnce()
    {
        var (client, backend) = Open();
        using var _ = client;
        await backend.CreateOnlyAsync("keep", "value");
        await backend.CreateOnlyAsync("gone", "value");
        var revision = (await backend.ReadObservedAsync("gone"))!.Revision;
        await backend.DeleteUnchangedAsync("gone", revision);

        Assert.IsNull(await backend.ReadObservedAsync("gone"));
        CollectionAssert.AreEqual(new[] { "keep" }, (await backend.ListKeysAsync("")).ToArray());
        await Assert.ThrowsExceptionAsync<StorageLifecycleConflictException>(() => backend.ReplaceUnchangedAsync("gone", "late", revision));
        await Assert.ThrowsExceptionAsync<StorageLifecycleConflictException>(() => backend.DeleteUnchangedAsync("gone", revision));

        var creates = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() => Won(() => backend.CreateOnlyAsync("gone", "again-" + i)))));
        Assert.AreEqual(1, creates.Count(won => won));
        StringAssert.StartsWith(await backend.GetAsync("gone"), "again-");
        Assert.AreEqual(2, (await backend.ListKeysAsync("")).Count);
        await Assert.ThrowsExceptionAsync<StorageLifecycleConflictException>(() => backend.CreateOnlyAsync("keep", "other"));
    }
}
