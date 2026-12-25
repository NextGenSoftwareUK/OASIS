using System.Text.Json;
using NextGenSoftware.OASIS.API.Native.EndPoint.Edge;
using OASIS.TestSupport;

// The Edge native facade writes on one device and reads on another. Signed: Tess (Claude).
using var server = new LoopbackHostedSyncServer();
using var firstFolder = new DeviceFolder();
using var secondFolder = new DeviceFolder();
await using var first = new OASISEdgeAPI(firstFolder.Options(server.AvatarId),
    new HttpClient { BaseAddress = server.BaseAddress });
await using var second = new OASISEdgeAPI(secondFolder.Options(server.AvatarId),
    new HttpClient { BaseAddress = server.BaseAddress });
var id = Guid.NewGuid();

await first.SaveEntityAsync(EdgeTestData.Note(id, "{\"text\":\"hello\"}"));
var pushed = await first.SetConnectivityAsync(true);
var pulled = await second.SetConnectivityAsync(true);
var read = await second.LoadEntityAsync<JsonElement>("note", id);

bool passed = !pushed.IsError && !pulled.IsError && read.Result != null;
Console.WriteLine($"{(passed ? "PASS" : "FAIL")} facade sync between two devices {pushed.Message} {pulled.Message}");
return passed ? 0 : 1;
