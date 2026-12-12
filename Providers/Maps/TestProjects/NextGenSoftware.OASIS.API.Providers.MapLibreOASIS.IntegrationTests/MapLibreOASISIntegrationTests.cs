using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.Shared.Maps.Search;

namespace NextGenSoftware.OASIS.API.Providers.MapLibreOASIS.IntegrationTests;

/// <summary>Calls the real public Nominatim place search behind MapLibreOASIS (no key needed). Never skipped.</summary>
[TestClass]
public class MapLibreOASISIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task PlaceSearch_finds_London()
    {
        var provider = new MapLibreOASIS();
        var result = await provider.PlaceSearch.SearchAsync(new MapPlaceSearchRequest("London", null, 3));
        Assert.IsFalse(result.IsError, result.Message);
        Assert.IsNotNull(result.Result);
        Assert.IsTrue(result.Result.Count > 0, "Nominatim returned no place for London.");
    }
}
