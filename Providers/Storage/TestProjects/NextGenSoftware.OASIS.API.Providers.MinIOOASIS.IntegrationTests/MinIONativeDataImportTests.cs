using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.MinIOOASIS.IntegrationTests;

/// <summary>Native data import against a disposable MinIO instance on loopback.</summary>
[TestClass]
[DoNotParallelize]
public class MinIONativeDataImportTests
{
    private static readonly string? Password = Environment.GetEnvironmentVariable("OASIS_MINIO_NATIVE_IMPORT_PASSWORD");
    private static readonly string AccessKey = Environment.GetEnvironmentVariable("OASIS_MINIO_NATIVE_IMPORT_ACCESS_KEY") ?? "importfixture";
    private static readonly int Port = int.Parse(Environment.GetEnvironmentVariable("OASIS_MINIO_NATIVE_IMPORT_PORT") ?? "19000",
        System.Globalization.CultureInfo.InvariantCulture);
    private static readonly string Endpoint = $"http://127.0.0.1:{Port}/";
    private readonly string _bucket = "native" + Guid.NewGuid().ToString("N");

    private NativeConnection Connection(string? secret = null) => new()
    {
        ["endpoint"] = Endpoint, ["accessKeyId"] = AccessKey, ["secretAccessKey"] = secret ?? Password!,
        ["buckets"] = _bucket
    };

    [TestMethod]
    public async Task ImportsAnotherApplicationsObjects()
    {
        if (string.IsNullOrEmpty(Password)) throw new InvalidOperationException("The disposable CI MinIO fixture is required.");
        using var admin = new AmazonS3Client(new BasicAWSCredentials(AccessKey, Password),
            new AmazonS3Config { ServiceURL = Endpoint, ForcePathStyle = true, AuthenticationRegion = "us-east-1" });
        await admin.PutBucketAsync(_bucket);
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            foreach (var (key, body) in new[] { ("a.json", "{\"name\":\"Ada\",\"age\":36}"), ("b/c.txt", "plain"), ("d.json", "not json") })
                await admin.PutObjectAsync(new PutObjectRequest { BucketName = _bucket, Key = key, ContentBody = body });

            // OASIS_S3_NATIVE_IMPORT_PRODUCT=AWSS3 runs the same reader through the AWS S3 provider identity.
            var product = Environment.GetEnvironmentVariable("OASIS_S3_NATIVE_IMPORT_PRODUCT") ?? "MinIO";
            INativeDataQueryProvider reader = product == "Tigris"
                ? new global::NextGenSoftware.OASIS.API.Providers.TigrisOASIS.TigrisOASIS("unused", "unused")
                : product == "AWSS3"
                ? new global::NextGenSoftware.OASIS.API.Providers.AWSS3OASIS.AWSS3OASIS(
                    new AmazonS3Client(new AnonymousAWSCredentials(), new Amazon.S3.AmazonS3Config { RegionEndpoint = Amazon.RegionEndpoint.USEast1, MaxErrorRetry = 0 }), "unused-bucket", () => new byte[32])
                : new MinIOOASIS("http://reader.invalid:9000", "unused", "unused");
            Assert.AreEqual(product + "OASIS", reader.NativeDataProviderType.ToString());
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(_bucket, sources.Result.Single().Name);

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync(_bucket, token, 1, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
                Assert.IsTrue(records.Count <= 3, "paging did not advance");
            } while (token != null);
            CollectionAssert.AreEqual(new[] { "a.json", "b/c.txt", "d.json" }, records.Select(record => record.NativeKey).ToArray());
            Assert.AreEqual("Ada", records[0].Fields["name"]);
            Assert.AreEqual(36L, records[0].Fields["age"]);
            Assert.AreEqual(5L, records[1].Fields["size"]);
            Assert.IsFalse(records[2].Fields.ContainsKey("name"));
            Assert.IsTrue(records.SelectMany(record => record.Fields.Values).All(NativeRecord.IsSupportedValue));

            Assert.AreEqual(reader.DescribeNativeConnection(Connection()), reader.DescribeVirtualQueryConnection(Connection()));
            var virtualResult = await reader.QueryNativeRecordsAsync(_bucket, "name", "Ada", new[] { "age" }, 1, Connection());
            Assert.IsFalse(virtualResult.IsError, virtualResult.Message);
            var virtualRecord = virtualResult.Result.Single();
            Assert.AreEqual(records[0].NativeKey, virtualRecord.NativeKey);
            Assert.AreEqual(36L, virtualRecord.Fields.Single().Value);

            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync("oasis", null!, 5, Connection())).ErrorCode);
            var wrong = await reader.ReadNativeRecordsAsync(_bucket, null!, 5, Connection("not-the-secret-123"));
            Assert.IsTrue(wrong.IsError);
            Assert.IsFalse(wrong.Message.Contains("not-the-secret-123"));
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            NativeConnectionGuard.AllowPrivateOverride = false;
            var secured = Connection();
            secured["endpoint"] = $"https://127.0.0.1:{Port}/";
            StringAssert.Contains((await reader.ListNativeDataSourcesAsync(secured)).Message, "not a public address");
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            foreach (var item in (await admin.ListObjectsV2Async(new ListObjectsV2Request { BucketName = _bucket })).S3Objects ?? new())
                await admin.DeleteObjectAsync(_bucket, item.Key);
            await admin.DeleteBucketAsync(_bucket);
        }
    }
}
