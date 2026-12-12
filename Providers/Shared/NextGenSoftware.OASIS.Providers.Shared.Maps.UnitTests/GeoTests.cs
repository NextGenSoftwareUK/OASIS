using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Contracts.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.Maps.Geo;

namespace NextGenSoftware.OASIS.Providers.Shared.Maps.UnitTests
{
    /// <summary>Pure geometry and polyline codecs of the shared map layer. Signed: Tess (Claude).</summary>
    [TestClass]
    public class GeoTests
    {
        [TestMethod]
        public void Haversine_KnownDistanceAndZero()
        {
            Assert.AreEqual(0, GeoMath.HaversineMetres(10, 20, 10, 20), 1e-6);
            double london = GeoMath.HaversineMetres(51.5074, -0.1278, 48.8566, 2.3522);
            Assert.IsTrue(london > 340_000 && london < 348_000, london.ToString());
            Assert.AreEqual(GeoMath.HaversineMetres(51.5, -0.1, 48.8, 2.3),
                GeoMath.HaversineMetres(new Geolocation(51.5, -0.1), new Geolocation(48.8, 2.3)), 1e-6);
        }

        [TestMethod]
        public void Haversine_RejectsNullLocations()
        {
            Assert.ThrowsException<ArgumentNullException>(() => GeoMath.HaversineMetres(null, new Geolocation(0, 0)));
            Assert.ThrowsException<ArgumentNullException>(() => GeoMath.HaversineMetres(new Geolocation(0, 0), null));
        }

        [TestMethod]
        public void Bearing_CardinalDirections()
        {
            Assert.AreEqual(0, GeoMath.BearingDegrees(0, 0, 1, 0), 1e-6);
            Assert.AreEqual(90, GeoMath.BearingDegrees(0, 0, 0, 1), 1e-6);
            Assert.AreEqual(180, GeoMath.BearingDegrees(1, 0, 0, 0), 1e-6);
            Assert.AreEqual(270, GeoMath.BearingDegrees(0, 1, 0, 0), 1e-6);
        }

        [TestMethod]
        public void Offset_TravelsTheRequestedDistanceAlongTheBearing()
        {
            var origin = new Geolocation(10, 20);
            var moved = GeoMath.Offset(origin, 5000, 45);
            Assert.AreEqual(5000, GeoMath.HaversineMetres(origin, moved), 0.5);
            Assert.AreEqual(45, GeoMath.BearingDegrees(origin.Latitude, origin.Longitude, moved.Latitude, moved.Longitude), 0.1);
            Assert.ThrowsException<ArgumentNullException>(() => GeoMath.Offset(null, 1, 1));
        }

        [TestMethod]
        public void Offset_WrapsLongitudeAcrossTheAntimeridian()
        {
            var moved = GeoMath.Offset(new Geolocation(0, 179.9), 50_000, 90);
            Assert.IsTrue(moved.Longitude < -179 && moved.Longitude >= -180, moved.Longitude.ToString());
        }

        [TestMethod]
        public void IsValid_ChecksRangesAndFiniteness()
        {
            Assert.IsTrue(GeoMath.IsValid(new Geolocation(90, 180)));
            Assert.IsTrue(GeoMath.IsValid(new Geolocation(-90, -180)));
            Assert.IsFalse(GeoMath.IsValid(null));
            Assert.IsFalse(GeoMath.IsValid(new Geolocation(90.1, 0)));
            Assert.IsFalse(GeoMath.IsValid(new Geolocation(0, -180.1)));
            Assert.IsFalse(GeoMath.IsValid(new Geolocation(double.NaN, 0)));
            Assert.AreEqual(180, GeoMath.ToDegrees(GeoMath.ToRadians(180)), 1e-9);
        }

        [TestMethod]
        public void GooglePolyline_DecodesTheDocumentedExampleAndRoundTrips()
        {
            var points = GooglePolylineCodec.Decode("_p~iF~ps|U_ulLnnqC_mqNvxq`@");
            Assert.AreEqual(3, points.Count);
            Assert.AreEqual(38.5, points[0].Latitude, 1e-9);
            Assert.AreEqual(-120.2, points[0].Longitude, 1e-9);
            Assert.AreEqual(43.252, points[2].Latitude, 1e-9);
            Assert.AreEqual(-126.453, points[2].Longitude, 1e-9);
            Assert.AreEqual("_p~iF~ps|U_ulLnnqC_mqNvxq`@", GooglePolylineCodec.Encode(points));
        }

        [TestMethod]
        public void GooglePolyline_RejectsMalformedInputAndInvalidPoints()
        {
            Assert.ThrowsException<ArgumentNullException>(() => GooglePolylineCodec.Decode(null));
            Assert.ThrowsException<ArgumentNullException>(() => GooglePolylineCodec.Encode(null));
            Assert.ThrowsException<InvalidDataException>(() => GooglePolylineCodec.Decode("_p~iF"));
            Assert.ThrowsException<InvalidDataException>(() => GooglePolylineCodec.Decode("_p~iF~ps|"));
            Assert.ThrowsException<InvalidDataException>(() => GooglePolylineCodec.Decode("\u0001abc"));
            Assert.ThrowsException<InvalidDataException>(() => GooglePolylineCodec.Decode(new string('~', 20)));
            Assert.ThrowsException<ArgumentException>(() => GooglePolylineCodec.Encode(new[] { new Geolocation(100, 0) }));
            Assert.AreEqual(0, GooglePolylineCodec.Decode("").Count);
        }

        [TestMethod]
        public void FlexiblePolyline_DecodesTheSpecificationExample()
        {
            var points = FlexiblePolylineCodec.Decode("BFoz5xJ67i1B1B7PzIhaxL7Y");
            Assert.AreEqual(4, points.Count);
            Assert.AreEqual(50.10228, points[0].Latitude, 1e-9);
            Assert.AreEqual(8.69821, points[0].Longitude, 1e-9);
        }

        [TestMethod]
        public void FlexiblePolyline_RejectsUnsupportedVersionAlphabetAndTruncation()
        {
            Assert.ThrowsException<ArgumentNullException>(() => FlexiblePolylineCodec.Decode(null));
            Assert.ThrowsException<InvalidDataException>(() => FlexiblePolylineCodec.Decode("CFoz5xJ"));
            Assert.ThrowsException<InvalidDataException>(() => FlexiblePolylineCodec.Decode("B!"));
            Assert.ThrowsException<InvalidDataException>(() => FlexiblePolylineCodec.Decode("B"));
            Assert.ThrowsException<InvalidDataException>(() => FlexiblePolylineCodec.Decode("BFoz5xJ6"));
            Assert.ThrowsException<InvalidDataException>(() => FlexiblePolylineCodec.Decode("Bé"));
        }

        [TestMethod]
        public void WebMercator_RoundTripsAndClampsPoles()
        {
            WebMercator.LatLonToMetres(51.5, -0.12, out double x, out double y);
            WebMercator.MetresToLatLon(x, y, out double lat, out double lon);
            Assert.AreEqual(51.5, lat, 1e-9);
            Assert.AreEqual(-0.12, lon, 1e-9);
            WebMercator.LatLonToMetres(90, 180, out double px, out double py);
            Assert.AreEqual(WebMercator.OriginShift, px, 1e-3);
            Assert.AreEqual(WebMercator.OriginShift, py, 1);
        }

        [TestMethod]
        public void WebMercator_TileIndexesAreClampedAndZoomIsBounded()
        {
            WebMercator.LatLonToTile(0, 0, 1, out int x, out int y);
            Assert.AreEqual(1, x);
            Assert.AreEqual(1, y);
            WebMercator.LatLonToTile(89, 180, 2, out x, out y);
            Assert.AreEqual(3, x);
            Assert.AreEqual(0, y);
            WebMercator.LatLonToTile(0, 0, 0, out x, out y);
            Assert.AreEqual(0, x + y);
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => WebMercator.LatLonToTile(0, 0, 31, out _, out _));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => WebMercator.LatLonToTile(0, 0, -1, out _, out _));
        }
    }
}
