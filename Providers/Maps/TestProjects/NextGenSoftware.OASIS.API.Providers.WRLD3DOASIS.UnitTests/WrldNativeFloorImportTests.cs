using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.WRLD3DOASIS.UnitTests;

[TestClass]
public sealed class WrldNativeFloorImportTests
{
    // Needs the pinned WRLD floor exports (OASIS_WRLD_MAIN_FLOOR, OASIS_WRLD_OTHER_FLOOR); excluded from the offline run.
    [TestMethod, TestCategory("NativeEngineFixture")]
    public async Task ReadsExactPublishedFloorFeaturesAndProjectsNativeGeometry()
    {
        var westport = Fixture("OASIS_WRLD_MAIN_FLOOR");
        var office = Fixture("OASIS_WRLD_OTHER_FLOOR");
        const string source = "wrld-floor-features";
        var reader = new WrldNativeFloorReader();
        var connection = new NativeConnection
        {
            ["buildingId"] = "westport_house",
            ["levelId"] = "westport-house-floor-1",
            ["floorGeoJsonBase64"] = Convert.ToBase64String(westport)
        };
        var listed = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(listed.IsError, listed.Message);
        Assert.AreEqual(source, listed.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("201", first.Result.Records.Single().NativeKey);
        Assert.AreEqual("building_outline", first.Result.Records.Single().Fields["WrldFeatureType"]);
        Assert.IsNotNull(first.Result.ContinuationToken);

        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1000, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual(87, next.Result.Records.Count);
        Assert.AreEqual("207", next.Result.Records[0].NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var projected = await reader.QueryNativeRecordsAsync(source, "WrldFeatureId", "207",
            ["WrldFeatureType", "WrldGeometry"], 1, connection);
        Assert.IsFalse(projected.IsError, projected.Message);
        var row = projected.Result.Single();
        Assert.AreEqual("207", row.NativeKey);
        Assert.AreEqual("elevator", row.Fields["WrldFeatureType"]);
        Assert.AreEqual("Polygon", ((JsonElement)row.Fields["WrldGeometry"]).GetProperty("type").GetString());
        Assert.AreEqual(2, row.Fields.Count);

        connection["floorGeoJsonBase64"] = Convert.ToBase64String(office);
        var changed = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsTrue(changed.IsError, "A cursor from the original floor bytes must be rejected.");
        var secondFloor = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(secondFloor.IsError, secondFloor.Message);
        Assert.AreEqual("1", secondFloor.Result.Records.Single().NativeKey);
        Assert.IsNull(secondFloor.Result.ContinuationToken);
    }

    private static byte[] Fixture(string name)
    {
        var path = Environment.GetEnvironmentVariable(name);
        Assert.IsFalse(string.IsNullOrWhiteSpace(path), $"Set {name} to the pinned WRLD floor export.");
        return File.ReadAllBytes(path!);
    }
}
