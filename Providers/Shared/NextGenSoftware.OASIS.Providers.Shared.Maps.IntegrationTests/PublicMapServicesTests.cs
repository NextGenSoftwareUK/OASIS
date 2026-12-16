using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Contracts.Enums;
using NextGenSoftware.OASIS.API.Contracts.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.Maps.Routing;
using NextGenSoftware.OASIS.Providers.Shared.Maps.Search;

namespace NextGenSoftware.OASIS.Providers.Shared.Maps.IntegrationTests
{
    /// <summary>
    /// Real calls to the public keyless OSRM demo and Nominatim services, one request each (their one-per-second gate is built
    /// into the clients). A failed call is a failed test; nothing is skipped. Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class PublicMapServicesTests
    {
        [TestMethod]
        public async Task Osrm_RoutesBetweenTwoBerlinPoints()
        {
            var service = new OsrmRoutingService();
            var route = await service.GetRouteAsync(new Geolocation(52.5200, 13.4050), new Geolocation(52.5163, 13.3777), RoutingType.Driving);
            Assert.IsFalse(route.IsError, route.Message);
            Assert.IsTrue(route.Result.Geometry.Count >= 2);
            Assert.IsTrue(route.Result.DistanceMetres > 1000 && route.Result.DistanceMetres < 10000, route.Result.DistanceMetres.ToString());
            Assert.IsTrue(route.Result.DurationSeconds > 0);
            Assert.AreEqual("osrm", route.Result.Source);
        }

        [TestMethod]
        public async Task Nominatim_FindsTheBrandenburgGate()
        {
            var service = new NominatimPlaceSearchService();
            var found = await service.SearchAsync(new MapPlaceSearchRequest("Brandenburger Tor, Berlin", limit: 3));
            Assert.IsFalse(found.IsError, found.Message);
            Assert.IsTrue(found.Result.Count > 0);
            var top = found.Result.First();
            Assert.IsTrue(System.Math.Abs(top.Location.Latitude - 52.5163) < 0.05 && System.Math.Abs(top.Location.Longitude - 13.3777) < 0.05, top.ToString());
        }
    }
}
