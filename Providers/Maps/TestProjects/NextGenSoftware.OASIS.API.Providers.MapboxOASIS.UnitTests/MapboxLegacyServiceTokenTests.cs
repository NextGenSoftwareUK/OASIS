using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Services.MapboxGeocoding;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Services.MapboxIsochrone;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Services.MapboxMaps;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Services.MapboxMatrix;

namespace NextGenSoftware.OASIS.API.Providers.MapboxOASIS.UnitTests;

/// <summary>
/// The Mapbox REST services take their access token from configuration (the constructor or
/// OASIS_MAPBOX_ACCESS_TOKEN) and never carry a built-in token.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class MapboxLegacyServiceTokenTests
{
    private const string Variable = "OASIS_MAPBOX_ACCESS_TOKEN";
    private string? _saved;

    [TestInitialize]
    public void ClearToken()
    {
        _saved = Environment.GetEnvironmentVariable(Variable);
        Environment.SetEnvironmentVariable(Variable, null);
    }

    [TestCleanup]
    public void RestoreToken() => Environment.SetEnvironmentVariable(Variable, _saved);

    public static IEnumerable<object[]> Services() => new[]
    {
        new object[] { "maps", (Func<object>)(() => new MapboxMapService()) },
        new object[] { "isochrone", (Func<object>)(() => new MapboxIsochrone()) },
        new object[] { "matrix", (Func<object>)(() => new MapboxMatrixService()) },
        new object[] { "geocoding", (Func<object>)(() => new MapboxGeocodingService()) }
    };

    [DataTestMethod]
    [DynamicData(nameof(Services), DynamicDataSourceType.Method)]
    public void WithoutAConfiguredToken_TheServiceRefusesToStart(string name, Func<object> create)
    {
        var error = Assert.ThrowsException<InvalidOperationException>(create, name);
        StringAssert.Contains(error.Message, Variable);
    }

    [TestMethod]
    public void AConfiguredTokenIsAccepted()
    {
        Environment.SetEnvironmentVariable(Variable, "test-token-not-real");
        Assert.IsNotNull(new MapboxMapService());
        Assert.IsNotNull(new MapboxIsochrone());
        Assert.IsNotNull(new MapboxMatrixService());
        Assert.IsNotNull(new MapboxGeocodingService());
    }
}
