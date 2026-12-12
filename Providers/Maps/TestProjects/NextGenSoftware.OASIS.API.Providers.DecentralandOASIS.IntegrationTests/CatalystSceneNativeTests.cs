using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.DecentralandOASIS.IntegrationTests;

[TestClass]
public class CatalystSceneNativeTests
{
    [TestMethod]
    public async Task ImportsImmutableSceneManifestsAndMapsTypedMetadata()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "scene-manifests";
        const string firstId = "bafkreifggocyhsyd5hfa2ro7cz33jnxqwialikr6xj4lzds5hsiquf6ch4";
        const string secondId = "bafkreihdkiefhdbngm4k6uqsuyezwl4dqpav5xcptj3qwq3wxhg5r5kboi";
        var connection = new NativeConnection
        {
            ["endpoint"] = "https://peer.decentraland.org/content/",
            ["entityIds"] = secondId + "," + firstId
        };
        var reader = new CatalystSceneNativeReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstId, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual(secondId, next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "entityId", secondId,
            ["title", "baseParcel", "parcelCount", "contentCount"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(secondId, row.NativeKey);
        Assert.AreEqual("METATOKYO2", row.Fields["title"]);
        Assert.AreEqual("-54,70", row.Fields["baseParcel"]);
        Assert.AreEqual(6L, row.Fields["parcelCount"]);
        Assert.AreEqual(33L, row.Fields["contentCount"]);

        var otherSelection = new NativeConnection(connection) { ["entityIds"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection);
        Assert.IsTrue(invalidCursor.IsError);
    }
}
