using System;
using System.Reflection;
using FluentAssertions;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

public sealed class GeoNftNearTests
{
    [Theory]
    [InlineData(51.5, -0.12, 51.501, -0.12, 111)]
    [InlineData(-33.9, 151.2, -33.9, 151.2, 0)]
    [InlineData(0, 179.9995, 0, -179.9995, 111)]
    public void DistanceIsMeasuredInMetresAnywhereOnTheGlobe(double lat1, double long1, double lat2, double long2, double metres)
    {
        var between = typeof(NFTManager).GetMethod("MetresBetween", BindingFlags.NonPublic | BindingFlags.Static)!;

        ((double)between.Invoke(null, new object[] { lat1, long1, lat2, long2 })!).Should().BeApproximately(metres, 1);
    }
}
