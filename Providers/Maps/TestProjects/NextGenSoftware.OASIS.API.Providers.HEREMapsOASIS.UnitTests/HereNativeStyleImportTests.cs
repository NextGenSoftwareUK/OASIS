using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.HEREMapsOASIS.UnitTests;

[TestClass]
[TestCategory("RequiresSetting")]
public sealed class HereNativeStyleImportTests
{
    [TestMethod]
    public async Task ImportsNightSchemeDefinitionsAndProjectsExactValues()
    {
        const string source = "here-harp-style-definitions";
        var path = Environment.GetEnvironmentVariable("OASIS_HERE_HARP_NIGHT_STYLE");
        Assert.IsFalse(string.IsNullOrWhiteSpace(path), "Set OASIS_HERE_HARP_NIGHT_STYLE to the pinned HERE export.");
        var reader = new HereNativeStyleReader();
        var connection = new NativeConnection
        {
            ["styleId"] = "night",
            ["styleJsonBase64"] = Convert.ToBase64String(File.ReadAllBytes(path!))
        };

        var available = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(available.IsError, available.Message);
        Assert.AreEqual(source, available.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        var water = first.Result.Records.Single();
        Assert.AreEqual("WaterPark.Color", water.NativeKey);
        Assert.AreEqual("normal.night", water.Fields["HEREBaseScheme"]);
        Assert.AreEqual("oslo", water.Fields["HEREBaseStyle"]);
        var expression = (JsonElement)water.Fields["HEREDefinitionValue"];
        Assert.AreEqual("interpolate", expression[0].GetString());
        Assert.AreEqual("#142C2F80", expression[4].GetString());
        Assert.IsNotNull(first.Result.ContinuationToken);

        var rest = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 500, connection);
        Assert.IsFalse(rest.IsError, rest.Message);
        Assert.AreEqual(212, rest.Result.Records.Count);
        Assert.AreEqual("WaterPark.Label.Color", rest.Result.Records[0].NativeKey);
        Assert.IsNull(rest.Result.ContinuationToken);
        var mapped = await reader.QueryNativeRecordsAsync(source, "HEREDefinitionKey", "WaterPark.Label.Color",
            ["HEREDefinitionValue", "HEREDefinitionValueType", "HEREBaseScheme"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        Assert.AreEqual("#455A49", mapped.Result.Single().Fields["HEREDefinitionValue"]);
        Assert.AreEqual("string", mapped.Result.Single().Fields["HEREDefinitionValueType"]);
        Assert.AreEqual(3, mapped.Result.Single().Fields.Count);

        connection["styleId"] = "different-night";
        var crossScope = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsTrue(crossScope.IsError, "A cursor must remain scoped to the selected style.");
    }
}
