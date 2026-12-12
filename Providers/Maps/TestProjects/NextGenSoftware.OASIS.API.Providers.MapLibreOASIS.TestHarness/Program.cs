// MapLibreOASIS test harness: runs a real place search against the public Nominatim service.
// Exit codes: 0 passed, 1 failed. No keys, no funds.
using NextGenSoftware.OASIS.API.Providers.MapLibreOASIS;
using NextGenSoftware.OASIS.Providers.Shared.Maps.Search;

var provider = new MapLibreOASIS();
var result = await provider.PlaceSearch.SearchAsync(new MapPlaceSearchRequest("London", null, 3));
var ok = !result.IsError && result.Result != null && result.Result.Count > 0;
Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] PlaceSearch.SearchAsync(London): {result.Message} ({result.Result?.Count ?? 0} places)");
Console.WriteLine(ok ? "MapLibreOASIS harness: all steps passed." : "MapLibreOASIS harness: 1 step(s) failed.");
return ok ? 0 : 1;
