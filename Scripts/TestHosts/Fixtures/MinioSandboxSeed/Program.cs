using System.Net;
using System.Text.Json;
using Amazon.S3;
using Amazon.S3.Model;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.MinIOOASIS;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
    ? value : throw new InvalidOperationException($"Missing sandbox input {name}.");

if (Required("OASIS_MINIO_SEED_SCOPE") != "owned-runner")
    throw new InvalidOperationException("The fixture requires an owned runner.");

const string bucket = "oasis-sandbox";
using var client = new AmazonS3Client(Required("OASIS_MINIO_SEED_ACCESS"), Required("OASIS_MINIO_SEED_PASSWORD"),
    new AmazonS3Config
    {
        ServiceURL = "http://minio:9000", ForcePathStyle = true,
        AuthenticationRegion = "us-east-1", Timeout = TimeSpan.FromSeconds(12), MaxErrorRetry = 0
    });
if ((await client.ListBucketsAsync()).Buckets.Any(candidate => candidate.BucketName == bucket))
    throw new InvalidOperationException("The fixture requires a new owned MinIO bucket.");
if ((await client.PutBucketAsync(new PutBucketRequest { BucketName = bucket })).HttpStatusCode != HttpStatusCode.OK)
    throw new InvalidOperationException("The owned MinIO bucket was not created.");

using var writer = new MinIOOASIS(client, bucket,
    () => PersistedPrivateKeyValueBackend.ResolveEnvironmentKey("CQL_MINIO_LOCAL_STORAGE_KEY"));
if ((await writer.ActivateProviderAsync()).IsError)
    throw new InvalidOperationException("The production MinIO writer did not activate.");

var actor = Guid.NewGuid();
var ids = new Guid[3];
for (var index = 0; index < ids.Length; index++)
{
    ids[index] = Guid.NewGuid();
    var row = new Holon
    {
        Id = ids[index], CreatedByAvatarId = actor, IsNewHolon = true, IsPublic = true,
        Name = $"Owned MinIO record {index + 1}"
    };
    var saved = await writer.SaveHolonAsync(row, saveChildren: false);
    if (saved.IsError || !saved.IsSaved)
        throw new InvalidOperationException("The production MinIO writer rejected an owned teaching record.");
}

foreach (var id in ids)
{
    var fetched = await writer.LoadHolonAsync(id, loadChildren: false);
    if (fetched.IsError || fetched.Result?.Id != id || !fetched.Result.IsPublic)
        throw new InvalidOperationException("The encrypted MinIO record did not round-trip as public.");
}

Console.WriteLine("OASIS_MINIO_SEED=" + JsonSerializer.Serialize(ids));
