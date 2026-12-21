using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Contracts.Enums;

namespace NextGenSoftware.OASIS.API.Providers.HEREMapsOASIS.UnitTests;

[TestClass]
public class HEREMapsOASISUnitTests
{
    [TestMethod]
    public void Constructor_registers_the_map_provider_identity()
    {
        var provider = new HEREMapsOASIS("test-key");
        Assert.AreEqual(MapProviderType.HEREMaps, provider.MapProviderType);
        Assert.IsFalse(string.IsNullOrWhiteSpace(provider.MapProviderName));
        Assert.IsNotNull(provider.PlaceSearch);
    }
}
