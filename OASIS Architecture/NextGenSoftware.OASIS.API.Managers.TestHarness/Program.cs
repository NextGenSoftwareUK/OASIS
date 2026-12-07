// Drives MapManager as a host with no map provider does. Nothing in the repo implements the Contracts
// IOASISMapProvider this manager takes, so there is no provider to run it against.
// Exit codes: 0 passed, 1 failed.
using NextGenSoftware.OASIS.API.Managers;
using System.Drawing;

var manager = new MapManager();
var refused = manager.CurrentMapProvider == null
    && !manager.DrawRouteOnMap(0f, 0f, 1f, 1f, Color.Red)
    && !manager.Draw3DObjectOnMap(new object(), 0f, 0f)
    && !manager.PanMapUp(1f);

Console.WriteLine($"[{(refused ? "PASS" : "FAIL")}] with no provider every map call reports failure");
return refused ? 0 : 1;
