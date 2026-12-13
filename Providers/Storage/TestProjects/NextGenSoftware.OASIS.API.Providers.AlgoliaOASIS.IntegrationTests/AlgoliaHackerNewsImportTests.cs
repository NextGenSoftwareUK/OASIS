using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.AlgoliaOASIS.IntegrationTests;

[TestClass]
public sealed class AlgoliaHackerNewsImportTests
{
    [TestMethod]
    public async Task ReadsExactPublicStoriesViaTheNormalAlgoliaEntryPoint()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "algolia-public-hn-stories";
        var settings = new NativeConnection { ["storyIds"] = "2,1" };
        var reader = new AlgoliaNativeDataReader();
        Assert.AreEqual("https://hn.algolia.com/api/v1/", reader.DescribeNativeConnection(settings));

        var listed = await reader.ListNativeDataSourcesAsync(settings);
        Assert.IsFalse(listed.IsError, listed.Message);
        Assert.AreEqual(source, listed.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, settings);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("1", first.Result.Records.Single().NativeKey);
        Assert.AreEqual("Y Combinator", first.Result.Records.Single().Fields["name"]);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, settings);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual("2", second.Result.Records.Single().NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);

        var projected = await reader.QueryNativeRecordsAsync(source, "HackerNewsStoryId", 2L,
            ["name", "HackerNewsPostedAtUnix"], 1, settings);
        Assert.IsFalse(projected.IsError, projected.Message);
        var row = projected.Result.Single();
        Assert.AreEqual("2", row.NativeKey);
        Assert.AreEqual("A Student's Guide to Startups", row.Fields["name"]);
        Assert.AreEqual(1160418628L, row.Fields["HackerNewsPostedAtUnix"]);
        Assert.IsFalse(row.Fields.ContainsKey("HackerNewsStoryId"));

        var mixed = await reader.ListNativeDataSourcesAsync(new NativeConnection { ["storyIds"] = "1", ["indexName"] = "private" });
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", mixed.ErrorCode);
        var foreign = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1,
            new NativeConnection { ["storyIds"] = "3" });
        Assert.IsTrue(foreign.IsError);
    }
}
