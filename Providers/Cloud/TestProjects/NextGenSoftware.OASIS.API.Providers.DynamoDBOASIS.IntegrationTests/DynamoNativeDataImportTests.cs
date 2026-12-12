using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS.IntegrationTests;

/// <summary>Native data import against a disposable DynamoDB Local (OASIS_DYNAMO_NATIVE_IMPORT_ENDPOINT).</summary>
[TestClass]
[DoNotParallelize]
public class DynamoNativeDataImportTests
{
    private static readonly string? Endpoint = Environment.GetEnvironmentVariable("OASIS_DYNAMO_NATIVE_IMPORT_ENDPOINT");
    private readonly string _table = "native" + Guid.NewGuid().ToString("N");

    private NativeConnection Connection() => new()
    {
        ["region"] = "us-east-1", ["accountId"] = "000000000000", ["accessKeyId"] = "localkey",
        ["secretAccessKey"] = "localsecret-value", ["endpoint"] = Endpoint!, ["tables"] = _table
    };

    [TestMethod]
    public async Task ImportsAnotherApplicationsTableWithoutWritingToIt()
    {
        if (string.IsNullOrEmpty(Endpoint)) Assert.Inconclusive("No disposable DynamoDB Local configured.");
        using var admin = new AmazonDynamoDBClient(new BasicAWSCredentials("localkey", "localsecret-value"),
            new AmazonDynamoDBConfig { ServiceURL = Endpoint, AuthenticationRegion = "us-east-1" });
        await admin.CreateTableAsync(new CreateTableRequest
        {
            TableName = _table,
            BillingMode = BillingMode.PAY_PER_REQUEST,
            KeySchema = new() { new("pk", KeyType.HASH), new("sk", KeyType.RANGE) },
            AttributeDefinitions = new() { new("pk", ScalarAttributeType.S), new("sk", ScalarAttributeType.N) }
        });
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            for (var index = 1; index <= 3; index++)
                await admin.PutItemAsync(_table, new()
                {
                    ["pk"] = new() { S = "a" }, ["sk"] = new() { N = index.ToString() }, ["name"] = new() { S = "n" + index },
                    ["price"] = new() { N = "1.5" }, ["active"] = new() { BOOL = true }, ["none"] = new() { NULL = true },
                    ["tags"] = new() { L = new() { new() { S = "x" } } }
                });

            // OASIS_DYNAMO_NATIVE_IMPORT_PRODUCT=AWS runs the same reader through AWSOASIS, which inherits it.
            var product = Environment.GetEnvironmentVariable("OASIS_DYNAMO_NATIVE_IMPORT_PRODUCT") ?? "DynamoDB";
            DynamoDBOASIS reader = product == "AWS"
                ? new global::NextGenSoftware.OASIS.API.Providers.AWSOASIS.AWSOASIS("us-east-1", "reader", "reader")
                : new DynamoDBOASIS("reader", "reader", "us-east-1");
            Assert.AreEqual(product + "OASIS", reader.NativeDataProviderType.ToString());
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(_table, sources.Result.Single().Name);

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync(_table, token, 2, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
            } while (token != null);
            CollectionAssert.AreEqual(new[] { "[\"a\",\"1\"]", "[\"a\",\"2\"]", "[\"a\",\"3\"]" }, records.Select(record => record.NativeKey).ToArray());
            var first = records[0].Fields;
            Assert.AreEqual("n1", first["name"]);
            Assert.AreEqual(1L, first["sk"]);
            Assert.AreEqual(1.5m, first["price"]);
            Assert.AreEqual(true, first["active"]);
            Assert.IsNull(first["none"]);
            Assert.AreEqual("[\"x\"]", first["tags"]);
            Assert.AreEqual(3, (await admin.ScanAsync(new ScanRequest { TableName = _table, ConsistentRead = true })).Count);

            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync("OasisHolons", null!, 5, Connection())).ErrorCode);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            Assert.AreEqual("dynamodb://us-east-1/000000000000", reader.DescribeNativeConnection(Connection()));
            NativeConnectionGuard.AllowPrivateOverride = false;
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(Connection())).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await admin.DeleteTableAsync(_table);
        }
    }
}
