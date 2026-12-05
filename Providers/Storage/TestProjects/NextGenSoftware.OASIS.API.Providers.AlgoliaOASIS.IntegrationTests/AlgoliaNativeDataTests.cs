using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.AlgoliaOASIS.IntegrationTests;

[TestClass]
public class AlgoliaNativeDataTests
{
    [TestMethod]
    public async Task BrowsesOwnedIndexObjectsAndProjectsApplicationFields()
    {
        string Required(string key) => Environment.GetEnvironmentVariable(key) is { Length: > 0 } value
            ? value : throw new InvalidOperationException("Missing the owned Algolia test setting " + key);
        var index = Required("ALGOLIA_TRACK4_INDEX");
        var connection = new NativeConnection
        {
            ["applicationId"] = Required("ALGOLIA_TRACK4_APPLICATION_ID"),
            ["indexName"] = index,
            ["apiKey"] = Required("ALGOLIA_TRACK4_BROWSE_KEY")
        };
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var reader = new AlgoliaNativeDataReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(index, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(index, null, 1, connection, deadline.Token);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(index, first.Result.ContinuationToken, 1, connection, deadline.Token);
        Assert.IsFalse(second.IsError, second.Message);
        CollectionAssert.AreEquivalent(new[] { "track4-alpha", "track4-omega" },
            first.Result.Records.Concat(second.Result.Records).Select(record => record.NativeKey).ToArray());

        var query = await reader.QueryNativeRecordsAsync(index, "score", 9L, ["label"], 1, connection, deadline.Token);
        Assert.IsFalse(query.IsError, query.Message);
        Assert.AreEqual("track4-omega", query.Result.Single().NativeKey);
        Assert.AreEqual("application-omega", query.Result.Single().Fields["label"]);
    }
}
