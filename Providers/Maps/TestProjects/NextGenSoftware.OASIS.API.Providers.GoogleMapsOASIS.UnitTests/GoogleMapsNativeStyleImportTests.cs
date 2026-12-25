using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.GoogleMapsOASIS.UnitTests;

[TestClass]
[TestCategory("RequiresSetting")]
public sealed class GoogleMapsNativeStyleImportTests
{
    [TestMethod]
    public async Task ImportsOrderedStylersAndQueriesExactValuesFromOfficialStyles()
    {
        const string source = "google-maps-style-stylers";
        var reader = new GoogleMapsNativeStyleReader();
        var connection = new NativeConnection
        {
            ["styleId"] = "grayscale",
            ["styleJsonBase64"] = Fixture("OASIS_GOOGLE_MAPS_GRAYSCALE_STYLE")
        };

        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("0:0", first.Result.Records.Single().NativeKey);
        Assert.AreEqual("#f5f5f5", first.Result.Records.Single().Fields["GoogleMapsStylerValue"]);
        Assert.IsNotNull(first.Result.ContinuationToken);

        var remainder = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 20, connection);
        Assert.IsFalse(remainder.IsError, remainder.Message);
        Assert.AreEqual(10, remainder.Result.Records.Count);
        Assert.AreEqual("1:0", remainder.Result.Records[0].NativeKey);
        Assert.AreEqual(-100L, remainder.Result.Records[0].Fields["GoogleMapsStylerValue"]);
        Assert.IsNull(remainder.Result.ContinuationToken);

        connection["styleJsonBase64"] = Fixture("OASIS_GOOGLE_MAPS_RETRO_STYLE");
        var changed = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsTrue(changed.IsError, "The cursor must reject a different style file.");
        connection["styleId"] = "retro";
        var full = await reader.ReadNativeRecordsAsync(source, null, 100, connection);
        Assert.IsFalse(full.IsError, full.Message);
        Assert.AreEqual(21, full.Result.Records.Count);

        var projected = await reader.QueryNativeRecordsAsync(source,
            "GoogleMapsFeatureType", "water", ["GoogleMapsElementType", "GoogleMapsStylerValue"], 10, connection);
        Assert.IsFalse(projected.IsError, projected.Message);
        var water = projected.Result.Single();
        Assert.AreEqual("20:0", water.NativeKey);
        Assert.AreEqual("geometry.fill", water.Fields["GoogleMapsElementType"]);
        Assert.AreEqual("#b9d3c2", water.Fields["GoogleMapsStylerValue"]);
        Assert.AreEqual(2, water.Fields.Count);
    }

    private static string Fixture(string name)
    {
        var path = Environment.GetEnvironmentVariable(name);
        Assert.IsFalse(string.IsNullOrWhiteSpace(path), $"Set {name} to the pinned Google Maps style.");
        return Convert.ToBase64String(File.ReadAllBytes(path!));
    }
}
