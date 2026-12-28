using System;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Amazon.S3;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.OASIS.Providers.Shared.S3;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.TestHarness
{
    public static class Program
    {
        private static string Required(string name)
            => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : throw new InvalidOperationException(name + " is required.");

        private static void Check(string step, bool passed)
        {
            if (!passed) throw new InvalidOperationException("FAIL " + step);
            Console.WriteLine("PASS " + step);
        }

        public static async Task<int> Main()
        {
                    using var client = new AmazonS3Client(Required("OASIS_S3_ACCESS_KEY"), Required("OASIS_S3_SECRET_KEY"),
            new AmazonS3Config { ServiceURL = Required("OASIS_S3_SERVICE_URL"), ForcePathStyle = true, MaxErrorRetry = 0 });
                    var store = new S3ObjectBackend(client, Required("OASIS_S3_BUCKET"), "kv-harness/" + Guid.NewGuid().ToString("N") + "/");
                    using var encrypted = new EncryptedKeyValueBackend(store, RandomNumberGenerator.GetBytes(32));
                    await encrypted.PutAsync("a", "value");
                    Check("encrypted round trip", await encrypted.GetAsync("a") == "value");
                    Check("stored encrypted", await store.GetAsync("a") != "value");
                    await encrypted.DeleteAsync("a");
                    Check("delete", await encrypted.GetAsync("a") == null);
            return 0;
        }
    }
}
