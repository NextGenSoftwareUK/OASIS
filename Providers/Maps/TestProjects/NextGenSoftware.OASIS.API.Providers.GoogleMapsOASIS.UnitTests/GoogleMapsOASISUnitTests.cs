using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Contracts.Enums;

namespace NextGenSoftware.OASIS.API.Providers.GoogleMapsOASIS.UnitTests;

[TestClass]
public class GoogleMapsOASISUnitTests
{
    [TestMethod]
    public void Constructor_registers_the_map_provider_identity()
    {
        var provider = new GoogleMapsOASIS("test-key");
        Assert.AreEqual(MapProviderType.GoogleMaps, provider.MapProviderType);
        Assert.IsFalse(string.IsNullOrWhiteSpace(provider.MapProviderName));
        Assert.IsNotNull(provider.PlaceSearch);
    }
}
