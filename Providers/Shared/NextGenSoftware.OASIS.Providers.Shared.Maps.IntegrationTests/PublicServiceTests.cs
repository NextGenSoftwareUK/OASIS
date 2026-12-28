using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Contracts.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.Maps.Geo;
using NextGenSoftware.OASIS.Providers.Shared.Maps.Routing;
using NextGenSoftware.OASIS.Providers.Shared.Maps.Search;

namespace NextGenSoftware.OASIS.Providers.Shared.Maps.IntegrationTests
{
    [TestClass]
    public class PublicServiceTests
    {
        // Calls the public OSRM and Nominatim instances; their one-request-per-second gate is built in.
        [TestMethod]
        public async Task Osrm_RoutesBetweenTwoPointsInLondon()
        {
            var route = await new OsrmRoutingService().GetRouteAsync(
                new Geolocation(51.5074, -0.1278), new Geolocation(51.5155, -0.0922), RoutingType.Driving);
            Assert.IsFalse(route.IsError, route.Message);
            Assert.IsTrue(route.Result.Geometry.Count >= 2);
        }

        [TestMethod]
        public async Task Nominatim_FindsAWellKnownPlace()
        {
            var found = await new NominatimPlaceSearchService().SearchAsync(new MapPlaceSearchRequest("Tower of London", limit: 1));
            Assert.IsFalse(found.IsError, found.Message);
            Assert.AreEqual(1, found.Result.Count);
            Assert.AreEqual(51.508, found.Result[0].Location.Latitude, 0.01);
        }
    }
}
