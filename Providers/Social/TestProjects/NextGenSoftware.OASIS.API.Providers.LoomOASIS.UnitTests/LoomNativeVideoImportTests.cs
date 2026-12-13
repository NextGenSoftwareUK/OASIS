using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.LoomOASIS.UnitTests;

[TestClass]
public sealed class LoomNativeVideoImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsExactPublicVideosAndProjectsMetadata()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string first = "0281766fa2d04bb788eaf19e65135184";
        const string second = "ed7a73eeac694c3ab3d139f26b57d08a";
        const string source = "loom-public-videos";
        var connection = new NativeConnection { ["videoIds"] = $"{second},{first}" };
        var reader = new LoomNativeVideoReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var page = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(page.IsError, page.Message);
        Assert.AreEqual(first, page.Result.Records.Single().NativeKey);
        Assert.AreEqual(1280, page.Result.Records.Single().Fields["LoomVideoWidth"]);
        Assert.IsNotNull(page.Result.ContinuationToken);

        var next = await reader.ReadNativeRecordsAsync(source, page.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual(second, next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "LoomVideoId", second,
            ["name", "LoomVideoWidth", "LoomVideoHeight"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var video = mapped.Result.Single();
        Assert.AreEqual(second, video.NativeKey);
        Assert.AreEqual("Video part recovery steps", video.Fields["name"]);
        Assert.AreEqual(1728, video.Fields["LoomVideoWidth"]);
        Assert.AreEqual(1296, video.Fields["LoomVideoHeight"]);
        Assert.IsFalse(video.Fields.ContainsKey("LoomVideoId"));

        connection["videoIds"] = second;
        var changed = await reader.ReadNativeRecordsAsync(source, page.Result.ContinuationToken, 1, connection);
        Assert.IsTrue(changed.IsError, "A cursor for a different video selection must be rejected.");
    }
}
