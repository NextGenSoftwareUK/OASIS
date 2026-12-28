using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Amazon.S3;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.OASIS.Providers.Shared.S3;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.IntegrationTests
{
    [TestClass]
    public class EncryptedBackendServerTests
    {
        private static string Required(string name)
            => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : throw new InvalidOperationException(name + " is required.");

                    [TestMethod]
                    public async Task EncryptedValues_AreNotStoredInPlainTextAndNeedTheSameKey()
                    {
                        using var client = new AmazonS3Client(Required("OASIS_S3_ACCESS_KEY"), Required("OASIS_S3_SECRET_KEY"),
                            new AmazonS3Config { ServiceURL = Required("OASIS_S3_SERVICE_URL"), ForcePathStyle = true, MaxErrorRetry = 0 });
                        var store = new S3ObjectBackend(client, Required("OASIS_S3_BUCKET"), "kv/" + Guid.NewGuid().ToString("N") + "/");
                        using var encrypted = new EncryptedKeyValueBackend(store, RandomNumberGenerator.GetBytes(32));
                        using var other = new EncryptedKeyValueBackend(store, RandomNumberGenerator.GetBytes(32));

                        await encrypted.PutAsync("secret", "plain words");
                        Assert.AreEqual("plain words", await encrypted.GetAsync("secret"));
                        Assert.IsFalse((await store.GetAsync("secret")).Contains("plain words", StringComparison.Ordinal));
                        await Assert.ThrowsExceptionAsync<InvalidDataException>(() => other.GetAsync("secret"));
                        await encrypted.DeleteAsync("secret");
                        Assert.IsNull(await encrypted.GetAsync("secret"));
                    }
    }
}
