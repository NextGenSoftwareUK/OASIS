using System;
using System.Threading.Tasks;
using Amazon.S3;
using NextGenSoftware.OASIS.Providers.Shared.S3;

namespace NextGenSoftware.OASIS.Providers.Shared.S3.TestHarness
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
                    var backend = new S3ObjectBackend(client, Required("OASIS_S3_BUCKET"), "harness/" + Guid.NewGuid().ToString("N") + "/");
                    await backend.VerifyAsync();
                    Check("verify", true);
                    await backend.PutAsync("a", "value");
                    Check("read back", await backend.GetAsync("a") == "value");
                    await backend.DeleteAsync("a");
                    Check("delete", await backend.GetAsync("a") == null);
            return 0;
        }
    }
}
