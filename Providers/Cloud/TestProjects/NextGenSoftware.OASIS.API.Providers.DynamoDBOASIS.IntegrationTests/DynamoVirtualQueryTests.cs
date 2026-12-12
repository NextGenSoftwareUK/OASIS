using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS.IntegrationTests;

/// <summary>Virtual mapping queries against the same disposable DynamoDB Local as the import test.</summary>
[TestClass]
[DoNotParallelize]
public class DynamoVirtualQueryTests
{
    private static readonly string? Endpoint = Environment.GetEnvironmentVariable("OASIS_DYNAMO_NATIVE_IMPORT_ENDPOINT");
    private readonly string _table = "native" + Guid.NewGuid().ToString("N");

    [TestMethod]
    public async Task FiltersInDynamoDbAndOrdersByImportIdentity()
    {
        if (string.IsNullOrEmpty(Endpoint)) Assert.Inconclusive("No disposable DynamoDB Local configured.");
        var connection = new NativeConnection
        {
            ["region"] = "us-east-1", ["accountId"] = "000000000000", ["accessKeyId"] = "localkey",
            ["secretAccessKey"] = "localsecret-value", ["endpoint"] = Endpoint!, ["tables"] = _table
        };
        using var admin = new AmazonDynamoDBClient(new BasicAWSCredentials("localkey", "localsecret-value"),
            new AmazonDynamoDBConfig { ServiceURL = Endpoint, AuthenticationRegion = "us-east-1" });
        await admin.CreateTableAsync(new CreateTableRequest
        {
            TableName = _table, BillingMode = BillingMode.PAY_PER_REQUEST,
            KeySchema = new() { new("id", KeyType.HASH) }, AttributeDefinitions = new() { new("id", ScalarAttributeType.S) }
        });
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            async Task Put(string id, params (string Name, AttributeValue Value)[] fields)
            {
                var item = fields.ToDictionary(field => field.Name, field => field.Value);
                item["id"] = new AttributeValue { S = id };
                await admin.PutItemAsync(_table, item);
            }
            await Put("c", ("name", new() { NULL = true }), ("active", new() { BOOL = true }), ("age", new() { N = "40" }));
            await Put("a", ("name", new() { S = "Ada " }), ("active", new() { BOOL = true }), ("age", new() { N = "36" }));
            await Put("b", ("name", new() { S = "Ada" }), ("active", new() { BOOL = false }), ("age", new() { N = "2.5" }));
            await Put("d", ("age", new() { S = "36" }));
            await Put("e", ("name", new() { S = "x.y" }), ("age", new() { N = "5000000000" }));

            var reader = new DynamoDBOASIS("reader", "reader", "us-east-1");
            async Task Matches(string expected, params NativeRecordFilter[] filters)
            {
                var found = await reader.QueryNativePredicateRecordsAsync(_table, filters, new[] { "name" }, 50, connection);
                Assert.IsFalse(found.IsError, found.Message);
                Assert.AreEqual(expected, string.Join(",", found.Result.Select(record => record.NativeKey)),
                    $"{filters[0].Field} {filters[0].Function} {filters[0].Operator} {filters[0].Value}");
            }
            NativeRecordFilter F(string field, CosmicQueryComparisonOperator operation, object value,
                NativeRecordFunction function = NativeRecordFunction.None) => new(field, operation, value, function);
            const CosmicQueryComparisonOperator Equal = CosmicQueryComparisonOperator.Equal;
            const CosmicQueryComparisonOperator NotEqual = CosmicQueryComparisonOperator.NotEqual;
            const CosmicQueryComparisonOperator Greater = CosmicQueryComparisonOperator.GreaterThan;
            string K(params string[] ids) => string.Join(",", ids.Select(id => "[\"" + id + "\"]"));

            await Matches(K("b"), F("name", Equal, "Ada"));
            await Matches(K("a", "c", "d", "e"), F("name", NotEqual, "Ada"));
            await Matches(K("a", "b"), F("name", Equal, "Ad", NativeRecordFunction.StartsWith));
            await Matches(K("e"), F("name", Equal, ".", NativeRecordFunction.Contains));
            await Matches(K("a", "c"), F("active", Equal, true));
            await Matches(K("a", "c", "e"), F("age", Greater, 3L));
            await Matches(K("a", "c"), F("age", Greater, 3));

            var limited = await reader.QueryNativeRecordsAsync(_table, "active", true, new[] { "name", "age" }, 1, connection);
            Assert.IsFalse(limited.IsError, limited.Message);
            var imported = await reader.ReadNativeRecordsAsync(_table, null!, 10, connection);
            Assert.IsTrue(imported.Result.Records.Any(record => record.NativeKey == limited.Result.Single().NativeKey));
            Assert.AreEqual(K("a"), limited.Result.Single().NativeKey);
            Assert.AreEqual(36L, limited.Result.Single().Fields["age"]);

            Assert.AreEqual("NATIVE_QUERY_INVALID", (await reader.QueryNativePredicateRecordsAsync(_table,
                new[] { F("name", Equal, "a", NativeRecordFunction.EndsWith) }, new[] { "name" }, 5, connection)).ErrorCode);
            NativeConnectionGuard.AllowPrivateOverride = false;
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.QueryNativeRecordsAsync(_table, "age", 1, new[] { "name" }, 5, connection)).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await admin.DeleteTableAsync(_table);
        }
    }
}
