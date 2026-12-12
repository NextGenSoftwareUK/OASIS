// NianticLightshipOASIS test harness: the Lightship Maps endpoints were shut down, so the provider must report that.
// Exit codes: 0 passed, 1 failed.
using NextGenSoftware.OASIS.API.Providers.NianticLightshipOASIS;

var provider = new NianticLightshipOASIS();
var refused = !provider.DrawRouteOnMap(0f, 0f, 1f, 1f) && provider.LastError == NianticLightshipOASIS.UnavailableReason;
Console.WriteLine($"[{(refused ? "PASS" : "FAIL")}] DrawRouteOnMap reports the Lightship sunset: {provider.LastError}");
return refused ? 0 : 1;
