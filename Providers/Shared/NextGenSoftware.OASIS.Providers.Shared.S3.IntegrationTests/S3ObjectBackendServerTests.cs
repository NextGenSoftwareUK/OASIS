using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;
using System.Threading.Tasks;
using Amazon.S3;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.Providers.Shared.S3;

namespace NextGenSoftware.OASIS.Providers.Shared.S3.IntegrationTests
{
    [TestClass]
    public class S3ObjectBackendServerTests
    {
        private static string Required(string name)
            => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : throw new InvalidOperationException(name + " is required.");

                    [TestMethod]
                    public async Task ConditionalObjectLifecycle_HoldsOnARealBucket()
                    {
                        using var client = new AmazonS3Client(Required("OASIS_S3_ACCESS_KEY"), Required("OASIS_S3_SECRET_KEY"),
                            new AmazonS3Config { ServiceURL = Required("OASIS_S3_SERVICE_URL"), ForcePathStyle = true, MaxErrorRetry = 0 });
                        var prefix = "it/" + Guid.NewGuid().ToString("N") + "/";
                        var backend = new S3ObjectBackend(client, Required("OASIS_S3_BUCKET"), prefix);

                        await backend.CreateOnlyAsync("a", "one");
                        await Assert.ThrowsExceptionAsync<StorageLifecycleConflictException>(() => backend.CreateOnlyAsync("a", "again"));
                        var first = await backend.ReadObservedAsync("a");
                        Assert.AreEqual("one", first.Value);
                        await backend.ReplaceUnchangedAsync("a", "two", first.Revision);
                        await Assert.ThrowsExceptionAsync<StorageLifecycleConflictException>(() => backend.ReplaceUnchangedAsync("a", "stale", first.Revision));
                        CollectionAssert.Contains((await backend.ListKeysAsync("a")).ToArray(), "a");
                        var second = await backend.ReadObservedAsync("a");
                        await backend.DeleteUnchangedAsync("a", second.Revision);
                        Assert.IsNull(await backend.GetAsync("a"));
                    }
    }
}
