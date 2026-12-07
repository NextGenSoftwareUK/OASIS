using System;
using System.Linq;
using System.Threading.Tasks;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.Providers.Shared.S3;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.TestSupport;

/// <summary>
/// The shared key-value provider base saving, loading and deleting holons through a real engine (an S3 object store). Needs
/// OASIS_S3_TEST_ENDPOINT, OASIS_S3_TEST_ACCESS_KEY and OASIS_S3_TEST_SECRET_KEY; it fails when they are missing.
/// Signed: Tess (Claude).
/// </summary>
public static class KeyValueProviderRoundTrip
{
    private sealed class Provider : KeyValueStorageProviderBase
    {
        public Provider(IKeyValueBackend backend) : base(backend, "kv-it:")
        {
            ProviderName = "MinIOOASIS";
            ProviderType = new EnumValue<ProviderType>(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.MinIOOASIS);
        }
    }

    private static string Require(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Set {name} to run against a real engine.");

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Key-value provider check failed: " + what);
    }

    public static async Task RunAsync(Action<string> report)
    {
        using var client = new AmazonS3Client(
            new BasicAWSCredentials(Require("OASIS_S3_TEST_ACCESS_KEY"), Require("OASIS_S3_TEST_SECRET_KEY")),
            new AmazonS3Config { ServiceURL = Require("OASIS_S3_TEST_ENDPOINT"), ForcePathStyle = true, MaxErrorRetry = 0, AuthenticationRegion = "us-east-1" });
        var bucket = "oasis-shared-kv-" + Guid.NewGuid().ToString("N")[..12];
        await client.PutBucketAsync(new PutBucketRequest { BucketName = bucket });
        var backend = new S3ObjectBackend(client, bucket);
        try
        {
            var provider = new Provider(backend);
            var activated = await provider.ActivateProviderAsync();
            Check(!activated.IsError, "activation: " + activated.Message);
            report("activated");

            var holon = new Holon { Id = Guid.NewGuid(), Name = "kv é" };
            var saved = await provider.SaveHolonAsync(holon);
            Check(!saved.IsError, "save: " + saved.Message);
            var loaded = await new Provider(backend) { IsProviderActivated = true }.LoadHolonAsync(holon.Id);
            Check(!loaded.IsError && loaded.Result?.Name == "kv é", "a second instance loads the saved holon: " + loaded.Message);
            report("save and load");

            var deleted = await provider.DeleteHolonAsync(holon.Id);
            Check(!deleted.IsError, "delete: " + deleted.Message);
            var after = await provider.LoadHolonAsync(holon.Id);
            Check(after.Result is null || after.Result.DeletedDate != default, "the deleted holon is not returned as live");
            report("delete");
        }
        finally
        {
            foreach (var key in await backend.ListKeysAsync("")) await backend.DeleteAsync(key);
            await client.DeleteBucketAsync(new DeleteBucketRequest { BucketName = bucket });
        }
    }
}
