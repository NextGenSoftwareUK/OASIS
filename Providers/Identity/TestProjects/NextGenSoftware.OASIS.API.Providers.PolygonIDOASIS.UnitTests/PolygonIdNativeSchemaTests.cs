using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.PolygonIDOASIS.UnitTests;

[TestClass]
public sealed class PolygonIdNativeSchemaTests
{
    [TestMethod]
    public async Task ImportsPinnedSchemasAndProjectsContentIdentity()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = PolygonIdNativeSchemaReader.Source;
        var connection = new NativeConnection { ["schemas"] = "auth-v1,age-v3" };
        var reader = new PolygonIdNativeSchemaReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("age-v3", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual("auth-v1", next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "PolygonIdSchemaKey", "age-v3", ["PolygonIdSourceCommit", "PolygonIdContentSha256", "PolygonIdContentBytes"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var schema = query.Result.Single();
        Assert.AreEqual("age-v3", schema.NativeKey);
        Assert.AreEqual(PolygonIdSchemaQuerySource.SourceCommit, schema.Fields["PolygonIdSourceCommit"]);
        Assert.AreEqual(PolygonIdSchemaQuerySource.ReviewedSha256("age-v3"), schema.Fields["PolygonIdContentSha256"]);
        Assert.IsTrue((int)schema.Fields["PolygonIdContentBytes"] > 0);
        Assert.IsFalse(schema.Fields.ContainsKey("PolygonIdSchemaJson"));

        var changed = new NativeConnection(connection) { ["schemas"] = "age-v3" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}
