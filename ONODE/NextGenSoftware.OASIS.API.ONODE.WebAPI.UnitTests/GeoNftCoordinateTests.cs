using System.Text.Json;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Request;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    public class GeoNftCoordinateTests
    {
        [Fact]
        public void Updating_a_geonft_keeps_the_decimal_places()
        {
            var request = JsonSerializer.Deserialize<UpdateWeb4GeoNFTRequest>("{\"Lat\":51.5007,\"Long\":-0.1246}");

            request.Lat.Should().Be(51.5007);
            request.Long.Should().Be(-0.1246);
        }
    }
}
