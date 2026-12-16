using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.MapboxOASIS.UnitTests;

[TestClass]
public sealed class MapboxNativeStyleImportTests
{
    // Needs the pinned Mapbox style exports (OASIS_MAPBOX_*_STYLE) supplied by the native qualification run, so the offline run excludes it by category.
    [TestMethod, TestCategory("MapboxStyleNative")]
    public async Task ImportsPublishedStyleLayersAndProjectsLegacyReferences()
    {
        const string source = "mapbox-style-layers";
        var basic = Fixture("OASIS_MAPBOX_BASIC_STYLE");
        var bright = Fixture("OASIS_MAPBOX_BRIGHT_STYLE");
        var reader = new MapboxNativeStyleReader();
        var connection = new NativeConnection
        {
            ["styleId"] = "basic-v8",
            ["styleJsonBase64"] = Convert.ToBase64String(basic)
        };

        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("background", first.Result.Records.Single().NativeKey);
        Assert.AreEqual(0L, first.Result.Records.Single().Fields["MapboxLayerOrder"]);
        Assert.IsNotNull(first.Result.ContinuationToken);

        var remainder = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1000, connection);
        Assert.IsFalse(remainder.IsError, remainder.Message);
        Assert.AreEqual(19, remainder.Result.Records.Count);
        Assert.AreEqual("landuse_overlay_national_park", remainder.Result.Records[0].NativeKey);
        Assert.IsNull(remainder.Result.ContinuationToken);

        connection["styleJsonBase64"] = Convert.ToBase64String(bright);
        var changed = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsTrue(changed.IsError, "The original cursor must reject a different style file.");
        connection["styleId"] = "bright-v8";
        var layers = await reader.ReadNativeRecordsAsync(source, null, 1000, connection);
        Assert.IsFalse(layers.IsError, layers.Message);
        Assert.AreEqual(99, layers.Result.Records.Count);

        var mapped = await reader.QueryNativeRecordsAsync(source, "MapboxLayerId", "water_offset",
            ["MapboxLayerType", "MapboxLayerReference", "MapboxLayerSource", "MapboxSourceLayer"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var record = mapped.Result.Single();
        Assert.AreEqual("water_offset", record.NativeKey);
        Assert.AreEqual("fill", record.Fields["MapboxLayerType"]);
        Assert.AreEqual("water", record.Fields["MapboxLayerReference"]);
        Assert.AreEqual("mapbox", record.Fields["MapboxLayerSource"]);
        Assert.AreEqual("water", record.Fields["MapboxSourceLayer"]);
        Assert.AreEqual(4, record.Fields.Count);
    }

    private static byte[] Fixture(string name)
    {
        var path = Environment.GetEnvironmentVariable(name);
        Assert.IsFalse(string.IsNullOrWhiteSpace(path), $"Set {name} to the pinned Mapbox style export.");
        return File.ReadAllBytes(path!);
    }
}
