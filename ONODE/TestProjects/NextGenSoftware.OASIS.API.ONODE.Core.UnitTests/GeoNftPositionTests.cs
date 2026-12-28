using System.Reflection;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Request;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

public sealed class GeoNftPositionTests
{
    [Theory]
    [InlineData("{\"Lat\":51.5074,\"Long\":-0.1278}", 51.5074, -0.1278)]
    [InlineData("{\"Lat\":51,\"Long\":0}", 51, 0)] // whole numbers from older clients
    public void AnUpdateKeepsTheExactPosition(string body, double latitude, double longitude)
    {
        var request = JsonSerializer.Deserialize<UpdateWeb4GeoNFTRequest>(body)!;

        Assert.Equal(latitude, request.Lat);
        Assert.Equal(longitude, request.Long);
    }

    [Theory]
    [InlineData(51.5074, -0.1278, 0)]
    [InlineData(51.5083, -0.1278, 100)]
    [InlineData(-51.5074, -0.1278, 11454000)]
    public void NearbySearchMeasuresMetresBetweenPositionsInDegrees(double latitude, double longitude, double metres)
    {
        var method = typeof(NFTManager).GetMethod("MetresBetween", BindingFlags.Static | BindingFlags.NonPublic)!;

        var measured = (double)method.Invoke(null, new object[] { 51.5074, -0.1278, latitude, longitude })!;

        Assert.InRange(measured, metres * 0.99, metres * 1.01 + 0.001);
    }
}
