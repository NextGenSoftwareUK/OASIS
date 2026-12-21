using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.CloudinaryOASIS.UnitTests;

[TestClass]
public sealed class CloudinaryNativeImageTests
{
    [TestMethod]
    public async Task ImportsDemoJpegMetadataAndProjectsImageDimensions()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "res.cloudinary.com/demo/image/upload";
        var connection = new NativeConnection { ["assets"] = "sample.jpg,dog.jpg" };
        var reader = new CloudinaryNativeImageReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("dog.jpg", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual("sample.jpg", next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "CloudinaryAsset", "dog.jpg", ["CloudinaryAsset", "CloudinaryOriginalWidth", "CloudinaryOriginalHeight"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var asset = query.Result.Single();
        Assert.AreEqual("dog.jpg", asset.NativeKey);
        Assert.AreEqual("dog.jpg", asset.Fields["CloudinaryAsset"]);
        Assert.IsTrue((int)asset.Fields["CloudinaryOriginalWidth"] > 0);
        Assert.IsTrue((int)asset.Fields["CloudinaryOriginalHeight"] > 0);
        Assert.IsFalse(asset.Fields.ContainsKey("CloudinaryOriginalBytes"));

        var changed = new NativeConnection(connection) { ["assets"] = "dog.jpg" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}
