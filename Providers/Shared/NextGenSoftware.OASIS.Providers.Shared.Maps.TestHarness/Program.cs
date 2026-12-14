using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Contracts.Enums;
using NextGenSoftware.OASIS.API.Contracts.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.Maps.Routing;
using NextGenSoftware.OASIS.Providers.Shared.Maps.Search;

// Real route and place search against the public keyless OSRM and Nominatim services; prints PASS or FAIL per step and exits 1 on any FAIL.
bool failed = false;
void Report(string step, bool ok, string detail) { Console.WriteLine((ok ? "PASS " : "FAIL ") + step + ": " + detail); failed |= !ok; }

var route = await new OsrmRoutingService().GetRouteAsync(new Geolocation(52.5200, 13.4050), new Geolocation(52.5163, 13.3777), RoutingType.Driving);
Report("osrm-route", !route.IsError && route.Result.DistanceMetres > 1000, route.IsError ? route.Message : route.Result.DistanceMetres + " m, " + route.Result.Geometry.Count + " points");

var search = await new NominatimPlaceSearchService().SearchAsync(new MapPlaceSearchRequest("Brandenburger Tor, Berlin", limit: 3));
Report("nominatim-search", !search.IsError && search.Result.Count > 0, search.IsError ? search.Message : search.Result.First().ToString());
return failed ? 1 : 0;
