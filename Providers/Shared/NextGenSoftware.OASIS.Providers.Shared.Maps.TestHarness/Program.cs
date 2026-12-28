using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Contracts.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.Maps.Geo;
using NextGenSoftware.OASIS.Providers.Shared.Maps.Routing;
using NextGenSoftware.OASIS.Providers.Shared.Maps.Search;

namespace NextGenSoftware.OASIS.Providers.Shared.Maps.TestHarness
{
    public static class Program
    {
        private static string Required(string name)
            => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : throw new InvalidOperationException(name + " is required.");

        private static void Check(string step, bool passed)
        {
            if (!passed) throw new InvalidOperationException("FAIL " + step);
            Console.WriteLine("PASS " + step);
        }

        public static async Task<int> Main()
        {
            var route = await new OsrmRoutingService().GetRouteAsync(
                new Geolocation(51.5074, -0.1278), new Geolocation(51.5155, -0.0922), RoutingType.Driving);
            Check("route " + route.Message, !route.IsError);
            var found = await new NominatimPlaceSearchService().SearchAsync(new MapPlaceSearchRequest("Tower of London", limit: 1));
            Check("search " + found.Message, !found.IsError && found.Result.Count == 1);
            return 0;
        }
    }
}
