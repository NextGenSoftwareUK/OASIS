using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Contracts.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.Maps.Geo;
using NextGenSoftware.OASIS.Providers.Shared.Maps.Routing;
using NextGenSoftware.OASIS.Providers.Shared.Maps.Search;
using System.IO;

namespace NextGenSoftware.OASIS.Providers.Shared.Maps.UnitTests
{
    [TestClass]
    public class GeoTests
    {
        [TestMethod]
        public void GooglePolyline_MatchesThePublishedExample()
        {
            var points = GooglePolylineCodec.Decode("_p~iF~ps|U_ulLnnqC_mqNvxq`@");
            Assert.AreEqual(3, points.Count);
            Assert.AreEqual(38.5, points[0].Latitude, 1e-9);
            Assert.AreEqual(-126.453, points[2].Longitude, 1e-9);
            Assert.AreEqual("_p~iF~ps|U_ulLnnqC_mqNvxq`@", GooglePolylineCodec.Encode(points));
        }

        [TestMethod]
        public void FlexiblePolyline_MatchesThePublishedExample()
        {
            var points = FlexiblePolylineCodec.Decode("BFoz5xJ67i1B1B7PzIhaxL7Y");
            Assert.AreEqual(4, points.Count);
            Assert.AreEqual(50.10228, points[0].Latitude, 1e-9);
            Assert.AreEqual(8.68752, points[3].Longitude, 1e-9);
        }

        [TestMethod]
        public void Codecs_RefuseTruncatedInput()
        {
            Assert.ThrowsException<InvalidDataException>(() => GooglePolylineCodec.Decode("_p~iF"));
            Assert.ThrowsException<InvalidDataException>(() => FlexiblePolylineCodec.Decode("B"));
        }

        [TestMethod]
        public void GeoMath_MeasuresOneDegreeOfLatitudeAndOffsetsBackToIt()
        {
            var distance = GeoMath.HaversineMetres(0, 0, 1, 0);
            Assert.AreEqual(111195, distance, 1);
            var moved = GeoMath.Offset(new Geolocation(0, 0), distance, 0);
            Assert.AreEqual(1, moved.Latitude, 1e-6);
            Assert.IsFalse(GeoMath.IsValid(new Geolocation(91, 0)));
        }

        [TestMethod]
        public void WebMercator_RoundTripsAndNamesTheTile()
        {
            WebMercator.LatLonToMetres(51.5, -0.12, out var x, out var y);
            WebMercator.MetresToLatLon(x, y, out var latitude, out var longitude);
            Assert.AreEqual(51.5, latitude, 1e-9);
            Assert.AreEqual(-0.12, longitude, 1e-9);
            WebMercator.LatLonToTile(0, 0, 1, out var tileX, out var tileY);
            Assert.AreEqual(1, tileX);
            Assert.AreEqual(1, tileY);
        }

        [TestMethod]
        public async Task Services_RefuseBadInputWithoutCallingOut()
        {
            Assert.ThrowsException<ArgumentException>(() => new OsrmRoutingService("http://example.invalid"));
            Assert.ThrowsException<ArgumentException>(() => new NominatimPlaceSearchService("http://example.invalid"));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new MapPlaceSearchRequest("x", limit: 51));
            var route = await new OsrmRoutingService().GetRouteAsync(new Geolocation(91, 0), new Geolocation(0, 0), RoutingType.Walking);
            Assert.IsTrue(route.IsError);
        }
    }
}
