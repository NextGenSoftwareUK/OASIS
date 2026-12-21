// HEREMapsOASIS test harness: runs a real place search for London against the live service.
// Exit codes: 0 passed, 1 failed, 2 the API key variable is missing.
// Environment: OASIS_HERE_ROUTING_API_KEY (required).
using NextGenSoftware.OASIS.API.Providers.HEREMapsOASIS;
using NextGenSoftware.OASIS.Providers.Shared.Maps.Search;

if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("OASIS_HERE_ROUTING_API_KEY"))) { Console.WriteLine("OASIS_HERE_ROUTING_API_KEY must be set."); return 2; }
var provider = new HEREMapsOASIS();
var result = await provider.PlaceSearch.SearchAsync(new MapPlaceSearchRequest("London", null, 3));
var ok = !result.IsError && result.Result != null && result.Result.Count > 0;
Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] PlaceSearch.SearchAsync(London): {result.Message} ({result.Result?.Count ?? 0} places)");
return ok ? 0 : 1;
