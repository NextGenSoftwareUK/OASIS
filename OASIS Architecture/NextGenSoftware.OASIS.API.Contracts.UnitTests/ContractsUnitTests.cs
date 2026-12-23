using NextGenSoftware.OASIS.API.Contracts.Enums;
using NextGenSoftware.OASIS.API.Contracts.Interfaces;

namespace NextGenSoftware.OASIS.API.Contracts.UnitTests;

public class DataModelsTests
{
    [Fact]
    public void BoundingBox_ShouldInitializeCorrectly()
    {
        var min = new Geolocation { Latitude = 40.0, Longitude = -74.0 };
        var max = new Geolocation { Latitude = 41.0, Longitude = -73.0 };

        var boundingBox = new BoundingBox { MinPoint = min, MaxPoint = max };

        Assert.Same(min, boundingBox.MinPoint);
        Assert.Same(max, boundingBox.MaxPoint);
        Assert.Equal("-74,40,-73,41", boundingBox.ToString());
    }

    [Fact]
    public void Geolocation_ShouldInitializeCorrectly()
    {
        var geolocation = new Geolocation(40.7128, -74.0060);

        Assert.Equal(40.7128, geolocation.Latitude);
        Assert.Equal(-74.0060, geolocation.Longitude);
        Assert.Equal(new[] { 40.7128, -74.0060 }, geolocation.ToLatLonArray());
        Assert.Equal(new[] { -74.0060, 40.7128 }, geolocation.ToLonLatArray());
    }

    [Fact]
    public void ForwardGeocodingResponse_ShouldInitializeCorrectly()
    {
        var results = new List<Geolocation> { new Geolocation(40.7128, -74.0060) };

        var response = new ForwardGeocodingResponse<Geolocation>(true, results);

        Assert.True(response.Success);
        Assert.Same(results, response.Data);
        Assert.Single(response.Data);
    }
}

public class EnumsTests
{
    [Fact]
    public void MapProviderType_ShouldHaveExpectedValues()
    {
        // Assert
        Assert.Equal(0, (int)MapProviderType.MapBox);
        Assert.Equal(1, (int)MapProviderType.WRLD3D);
        Assert.Equal(2, (int)MapProviderType.GoMap);
        Assert.Equal(3, (int)MapProviderType.NianticLightship);
        Assert.Equal(4, (int)MapProviderType.GoogleMaps);
        Assert.Equal(5, (int)MapProviderType.MapLibre);
        Assert.Equal(6, (int)MapProviderType.HEREMaps);
        Assert.Equal(7, Enum.GetValues<MapProviderType>().Length);
    }

    [Fact]
    public void RoutingType_ShouldHaveExpectedValues()
    {
        // Assert
        Assert.Equal(0, (int)RoutingType.Walking);
        Assert.Equal(1, (int)RoutingType.Driving);
        Assert.Equal(2, (int)RoutingType.Cycling);
        Assert.Equal(3, Enum.GetValues<RoutingType>().Length);
    }
}

public class InterfacesTests
{
    [Fact]
    public void IRequest_ShouldBeInterface()
    {
        // Assert
        Assert.True(typeof(IRequest).IsInterface);
    }

    [Fact]
    public void IBatchRequest_ShouldBeInterface()
    {
        // Assert
        Assert.True(typeof(IBatchRequest).IsInterface);
    }

    [Fact]
    public void IOASISMapProvider_ShouldBeInterface()
    {
        // Assert
        Assert.True(typeof(IOASISMapProvider).IsInterface);
    }

    [Fact]
    public void IDirectionsAPIProvider_ShouldBeInterface()
    {
        // Assert
        Assert.True(typeof(IDirectionsAPIProvider).IsInterface);
    }

    [Fact]
    public void IForwardGeocodingProvider_ShouldBeInterface()
    {
        // Assert
        Assert.True(typeof(IForwardGeocodingProvider).IsInterface);
    }

    [Fact]
    public void IPointOfInterest_ShouldBeInterface()
    {
        // Assert
        Assert.True(typeof(IPointOfInterest).IsInterface);
    }
}
