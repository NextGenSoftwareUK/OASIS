using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace NextGenSoftware.OASIS.API.Providers.AzureCosmosDBOASIS.UnitTests;

/// <summary>The Cosmos native reader's document conversion, paging query and container allowlist, without a live account.</summary>
[TestClass]
public class CosmosNativeDataImportTests
{
    private static AzureCosmosDBOASIS Provider(string? nativeDatabase, string? containers, string oasisDatabase = "oasis") =>
        new AzureCosmosDBOASIS(new Uri("https://localhost:8081"), "key", oasisDatabase,
            new List<string> { "avatarItems", "avatarDetailItems", "holonItems" })
        { NativeImportDatabaseName = nativeDatabase, NativeImportContainers = containers };

    [TestMethod]
    public void DocumentsBecomeRecordsKeyedByIdWithScalarFields()
    {
        var document = JObject.Parse(@"{
            'id': 'c-1', 'name': 'Ada', 'age': 36, 'rating': 4.5, 'vip': true, 'note': null,
            'address': { 'city': 'London' }, 'tags': ['a','b'],
            '_rid': 'x', '_self': 'y', '_etag': 'z', '_attachments': 'a', '_ts': 1 }");

        var record = AzureCosmosDBOASIS.ToNativeRecord("customers", document);

        Assert.AreEqual("customers", record.SourceName);
        Assert.AreEqual("c-1", record.NativeKey);
        Assert.AreEqual("Ada", record.Fields["name"]);
        Assert.AreEqual(36L, record.Fields["age"]);
        Assert.AreEqual(4.5, record.Fields["rating"]);
        Assert.AreEqual(true, record.Fields["vip"]);
        Assert.IsNull(record.Fields["note"]);
        Assert.AreEqual("{\"city\":\"London\"}", record.Fields["address"]);
        Assert.AreEqual("[\"a\",\"b\"]", record.Fields["tags"]);
        Assert.IsFalse(record.Fields.Keys.Any(key => key.StartsWith("_")));
    }

    [TestMethod]
    public void DocumentWithoutAStringIdHasNoStableKeyAndIsRefused()
    {
        Assert.ThrowsException<InvalidOperationException>(() => AzureCosmosDBOASIS.ToNativeRecord("customers", JObject.Parse("{'name':'x'}")));
        Assert.ThrowsException<InvalidOperationException>(() => AzureCosmosDBOASIS.ToNativeRecord("customers", JObject.Parse("{'id':7}")));
    }

    [TestMethod]
    public void PageQueryOrdersByIdAndResumesAfterTheLastKey()
    {
        var first = AzureCosmosDBOASIS.NativePageQuery(null, 10);
        StringAssert.Contains(first.QueryText, "ORDER BY c.id");
        Assert.IsFalse(first.QueryText.Contains("@after"));
        Assert.AreEqual(11, first.GetQueryParameters().Single(parameter => parameter.Name == "@take").Value);

        var next = AzureCosmosDBOASIS.NativePageQuery("c-9", 10);
        StringAssert.Contains(next.QueryText, "c.id > @after");
        Assert.AreEqual("c-9", next.GetQueryParameters().Single(parameter => parameter.Name == "@after").Value);
    }

    [TestMethod]
    public void VirtualQueryProjectsOnlySelectedFieldsAndBindsTheWholeConjunction()
    {
        const string literal = "Gold' OR true";
        var query = AzureCosmosDBOASIS.NativeVirtualQuery(
            new[] { new KeyValuePair<string, object>("tier", literal),
                new KeyValuePair<string, object>("active", true) }, new[] { "name" }, 1);

        StringAssert.StartsWith(query.QueryText, "SELECT TOP @take VALUE ");
        StringAssert.Contains(query.QueryText, """{"id": c["id"], "name": c["name"]}""");
        StringAssert.Contains(query.QueryText, """WHERE IS_STRING(c["tier"]) AND c["tier"] = @match0 AND IS_BOOL(c["active"]) AND c["active"] = @match1 ORDER BY c.id""");
        Assert.IsFalse(query.QueryText.Contains(literal));
        var parameters = query.GetQueryParameters().ToDictionary(parameter => parameter.Name, parameter => parameter.Value);
        Assert.AreEqual(1, parameters["@take"]);
        Assert.AreEqual(literal, parameters["@match0"]);
        Assert.AreEqual(true, parameters["@match1"]);
    }

    [TestMethod]
    public void TypedProjectionKeepsNativeSourceIdentityAndExactCellStates()
    {
        var columns = new[]
        {
            new NativeProjectionColumn("stamp", "when", typeof(string)),
            new NativeProjectionColumn("visible", "isVisible", typeof(bool)),
            new NativeProjectionColumn("note", "firstNote", typeof(string), nullable: true),
            new NativeProjectionColumn("absent", "otherNote", typeof(string), nullable: true)
        };
        var document = Newtonsoft.Json.JsonConvert.DeserializeObject<AzureCosmosDBOASIS.VirtualProjectionDocument>(
            """{"id":"c-1","stamp":"2026-11-30T10:00:00Z","visible":true,"note":null}""");
        var row = AzureCosmosDBOASIS.ToNativeProjectionRow("customers", document!.Value, columns);

        Assert.AreEqual("c-1", row.NativeKey);
        Assert.AreEqual("2026-11-30T10:00:00Z", row.Cells[0].Value);
        Assert.AreEqual(true, row.Cells[1].Value);
        Assert.AreEqual(NativeProjectionValueState.Null, row.Cells[2].State);
        Assert.AreEqual(NativeProjectionValueState.Missing, row.Cells[3].State);
        Assert.IsFalse(NativeProjectionResults.Capture("customers", columns, new[] { row }).IsError);
        Assert.IsTrue(NativeProjectionResults.Capture("customers", columns, new[] { row, row }).IsError);
    }

    [TestMethod]
    public async Task TypedProjectionRefusesAnUnadmittedDomainBeforeAnyRead()
    {
        var provider = (INativeDataProjectionQueryProvider)Provider("shop", "customers");
        var filters = new[] { new NativeRecordFilter("tier", CosmicQueryComparisonOperator.Equal, "Gold") };
        var columns = new[] { new NativeProjectionColumn("points", "value", typeof(long)) };
        var result = await provider.QueryNativeProjectionRecordsAsync("customers", filters, columns, 1);
        Assert.AreEqual("NATIVE_PROJECTION_QUERY_INVALID", result.ErrorCode);
        Assert.IsNull(result.Result);
    }

    [TestMethod]
    public void VirtualIdentityRequiresIdAsTheOnlyPartitionKey()
    {
        Assert.IsTrue(AzureCosmosDBOASIS.HasStableVirtualIdentity(new[] { "/id" }));
        Assert.IsFalse(AzureCosmosDBOASIS.HasStableVirtualIdentity(new[] { "/tenant" }));
        Assert.IsFalse(AzureCosmosDBOASIS.HasStableVirtualIdentity(new[] { "/tenant", "/id" }));
        Assert.IsFalse(AzureCosmosDBOASIS.HasStableVirtualIdentity(Array.Empty<string>()));
    }

    [TestMethod]
    public async Task UnconfiguredAndOasisOwnedSourcesAreRefusedBeforeAnyRead()
    {
        Assert.AreEqual("NATIVE_IMPORT_UNAVAILABLE", (await Provider(null, "customers").ListNativeDataSourcesAsync()).ErrorCode);
        Assert.AreEqual("NATIVE_IMPORT_UNAVAILABLE", (await Provider("shop", null).ListNativeDataSourcesAsync()).ErrorCode);

        var own = await Provider("oasis", "customers, holonItems").ListNativeDataSourcesAsync();
        Assert.AreEqual("NATIVE_IMPORT_UNAVAILABLE", own.ErrorCode);
        StringAssert.Contains(own.Message, "holonItems");

        var notListed = await Provider("shop", "customers").ReadNativeRecordsAsync("orders", null, 5);
        Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", notListed.ErrorCode);
    }

    [TestMethod]
    public void TypedStringInequalityPreservesExplicitNullAndBoundParameters()
    {
        const string value = "Gold' OR true";
        var query = AzureCosmosDBOASIS.NativeVirtualQuery(
            new[] { new NativeRecordFilter("tier", CosmicQueryComparisonOperator.NotEqual, value) },
            new[] { "name" }, 10);
        StringAssert.Contains(query.QueryText, "(IS_STRING(c[\"tier\"]) AND c[\"tier\"] != @match0 OR IS_NULL(c[\"tier\"]))");
        Assert.IsFalse(query.QueryText.Contains(value));
        Assert.AreEqual(value, query.GetQueryParameters().Single(p => p.Name == "@match0").Value);
    }

    [TestMethod]
    public async Task UnadmittedTypedFunctionsAndNumericDomainsRefuseBeforeOpeningTheSource()
    {
        var provider = Provider("shop", "customers");
        foreach (var filter in new[]
        {
            new NativeRecordFilter("name", CosmicQueryComparisonOperator.Equal, 2L, NativeRecordFunction.Utf16Length),
            new NativeRecordFilter("points", CosmicQueryComparisonOperator.GreaterThan, 9007199254740993L)
        })
        {
            var read = await provider.QueryNativePredicateRecordsAsync("customers", new[] { filter }, new[] { "name" }, 1);
            Assert.IsTrue(read.IsError);
            Assert.AreEqual("NATIVE_QUERY_INVALID", read.ErrorCode);
            Assert.IsFalse(read.IsLoaded);
            Assert.IsNull(read.Result);
        }
    }
}
