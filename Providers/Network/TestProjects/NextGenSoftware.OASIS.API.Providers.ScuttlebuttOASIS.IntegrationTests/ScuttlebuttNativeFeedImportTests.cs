using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ScuttlebuttOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class ScuttlebuttNativeFeedImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsPersistedOwnedFeedRecordsWithAReadOnlyToken()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var endpoint = Environment.GetEnvironmentVariable("OASIS_TRACK4_SSB_URL");
        var token = Environment.GetEnvironmentVariable("OASIS_TRACK4_SSB_READER_TOKEN");
        var feed = Environment.GetEnvironmentVariable("OASIS_TRACK4_SSB_FEED");
        Assert.IsFalse(string.IsNullOrWhiteSpace(endpoint));
        Assert.IsFalse(string.IsNullOrWhiteSpace(token));
        Assert.IsFalse(string.IsNullOrWhiteSpace(feed));
        var original = NativeConnectionGuard.AllowPrivateOverride;
        try
        {
            NativeConnectionGuard.AllowPrivateOverride = true;
            var connection = new NativeConnection
            {
                ["serviceUrl"] = endpoint!,
                ["serviceToken"] = token!,
                ["feedId"] = feed!,
                ["keys"] = JsonSerializer.Serialize(new[] { "feed/b", "feed/a" })
            };
            var reader = new ScuttlebuttNativeFeedReader();
            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(feed, sources.Result.Single().Name);

            var first = await reader.ReadNativeRecordsAsync(feed!, null, 1, connection);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual("feed/a", first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(feed!, first.Result.ContinuationToken, 1, connection);
            Assert.IsFalse(second.IsError, second.Message);
            Assert.AreEqual("feed/b", second.Result.Records.Single().NativeKey);
            Assert.IsNull(second.Result.ContinuationToken);

            var found = await reader.QueryNativeRecordsAsync(feed!, "ScuttlebuttKey", "feed/b",
                ["ScuttlebuttValue", "ScuttlebuttFeedId"], 1, connection);
            Assert.IsFalse(found.IsError, found.Message);
            var record = found.Result.Single();
            Assert.AreEqual("retained ☄", record.Fields["ScuttlebuttValue"]);
            Assert.AreEqual(feed, record.Fields["ScuttlebuttFeedId"]);
            Assert.IsFalse(record.Fields.ContainsKey("ScuttlebuttKey"));

            var removed = new NativeConnection(connection) { ["keys"] = JsonSerializer.Serialize(new[] { "feed/deleted" }) };
            Assert.IsTrue((await reader.ReadNativeRecordsAsync(feed!, null, 1, removed)).IsError);
            Assert.IsTrue((await reader.ReadNativeRecordsAsync(feed!, first.Result.ContinuationToken, 1, removed)).IsError);
            var wrongFeed = "@" + (feed![1] == 'A' ? 'B' : 'A') + feed[2..];
            var foreign = new NativeConnection(connection) { ["feedId"] = wrongFeed };
            Assert.IsTrue((await reader.ListNativeDataSourcesAsync(foreign)).IsError);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = original;
        }
    }
}
