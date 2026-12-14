using System;
using System.Linq;
using System.Threading.Tasks;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.OASIS.API.Core.Helpers;

namespace NextGenSoftware.OASIS.Providers.Shared.S3.TestSupport;

/// <summary>
/// The whole object backend contract against a real S3 engine, shared by the integration test and the harness. Needs
/// OASIS_S3_TEST_ENDPOINT, OASIS_S3_TEST_ACCESS_KEY and OASIS_S3_TEST_SECRET_KEY; it fails when they are missing.
/// Signed: Tess (Claude).
/// </summary>
public static class S3RoundTrip
{
    private static string Require(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Set {name} to run against a real S3 engine.");

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("S3 contract failed: " + what);
    }

    private static async Task ExpectConflict(Func<Task> operation, string what)
    {
        try { await operation(); }
        catch (StorageLifecycleConflictException) { return; }
        throw new InvalidOperationException("S3 contract failed: no conflict for " + what);
    }

    public static async Task RunAsync(Action<string> report)
    {
        using var client = new AmazonS3Client(
            new BasicAWSCredentials(Require("OASIS_S3_TEST_ACCESS_KEY"), Require("OASIS_S3_TEST_SECRET_KEY")),
            new AmazonS3Config { ServiceURL = Require("OASIS_S3_TEST_ENDPOINT"), ForcePathStyle = true, MaxErrorRetry = 0, AuthenticationRegion = "us-east-1" });
        var bucket = "oasis-shared-s3-" + Guid.NewGuid().ToString("N")[..12];
        await client.PutBucketAsync(new PutBucketRequest { BucketName = bucket });
        var backend = new S3ObjectBackend(client, bucket, "it/");
        try
        {
            await backend.VerifyAsync();
            report("bucket verified");
            Check(await backend.GetAsync("missing") is null, "a missing key reads as null");

            await backend.CreateOnlyAsync("a b+c", "first é");
            await ExpectConflict(() => backend.CreateOnlyAsync("a b+c", "second"), "create over an existing key");
            var observed = await backend.ReadObservedAsync("a b+c");
            Check(observed!.Value == "first é", "the created value reads back");
            report("create-only and read back");

            await backend.ReplaceUnchangedAsync("a b+c", "second", observed.Revision);
            await ExpectConflict(() => backend.ReplaceUnchangedAsync("a b+c", "third", observed.Revision), "replace with a stale revision");
            await ExpectConflict(() => backend.DeleteUnchangedAsync("a b+c", observed.Revision), "delete with a stale revision");
            Check(await backend.GetAsync("a b+c") == "second", "the stale writes changed nothing");
            report("conditional replace and delete");

            await backend.PutAsync("list/one", "1");
            await backend.PutAsync("list/two", "2");
            var keys = await backend.ListKeysAsync("list/");
            Check(keys.OrderBy(k => k, StringComparer.Ordinal).SequenceEqual(new[] { "list/one", "list/two" }), "listing returns the prefix");
            report("listing");

            await backend.DeleteAsync("list/one");
            await backend.DeleteAsync("list/one");
            await backend.DeleteAsync("list/two");
            var current = await backend.ReadObservedAsync("a b+c");
            await backend.DeleteUnchangedAsync("a b+c", current!.Revision);
            Check((await backend.ListKeysAsync("")).Count == 0, "every object is deleted");
            report("delete");
        }
        finally
        {
            // A conditional delete leaves a tombstone object that the backend does not list, so empty the bucket itself.
            var left = await client.ListObjectsV2Async(new ListObjectsV2Request { BucketName = bucket });
            foreach (var item in left.S3Objects ?? new()) await client.DeleteObjectAsync(bucket, item.Key);
            await client.DeleteBucketAsync(new DeleteBucketRequest { BucketName = bucket });
        }
    }
}
