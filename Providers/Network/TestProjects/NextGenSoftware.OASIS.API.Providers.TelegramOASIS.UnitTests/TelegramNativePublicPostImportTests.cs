using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.TelegramOASIS.UnitTests;

[TestClass]
public sealed class TelegramNativePublicPostImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsExactPostsFromTwoPublicChannelsAndProjectsPublishTimes()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "telegram-public-post";
        var reader = new TelegramNativePublicPostReader();
        var connection = new NativeConnection { ["channel"] = "Telegram", ["postIds"] = "460,458" };
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("telegram/458", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual("telegram/460", second.Result.Records.Single().NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);

        var projected = await reader.QueryNativeRecordsAsync(source, "TelegramPublicPostId", "460",
            ["TelegramPublicPostUrl", "TelegramPublicPostPublishedUtc"], 1, connection);
        Assert.IsFalse(projected.IsError, projected.Message);
        var post = projected.Result.Single();
        Assert.AreEqual("telegram/460", post.NativeKey);
        Assert.AreEqual("https://t.me/telegram/460", post.Fields["TelegramPublicPostUrl"]);
        Assert.AreEqual("2026-08-26T19:12:34.0000000+00:00", post.Fields["TelegramPublicPostPublishedUtc"]);
        Assert.IsFalse(post.Fields.ContainsKey("TelegramPublicPostId"));

        var other = new NativeConnection { ["channel"] = "durov", ["postIds"] = "43" };
        var record = await reader.ReadNativeRecordsAsync(source, null, 1, other);
        Assert.IsFalse(record.IsError, record.Message);
        Assert.AreEqual("durov/43", record.Result.Records.Single().NativeKey);
        Assert.AreEqual("2016-10-09T18:53:49.0000000+00:00",
            record.Result.Records.Single().Fields["TelegramPublicPostPublishedUtc"]);
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, other)).IsError);
    }
}
