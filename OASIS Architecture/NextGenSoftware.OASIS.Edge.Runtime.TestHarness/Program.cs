using System.Text.Json;
using NextGenSoftware.OASIS.Edge.Runtime;
using OASIS.TestSupport;

// An Edge runtime writes offline, reconnects and a second runtime reads it. Signed: Tess (Claude).
using var server = new LoopbackHostedSyncServer();
using var phoneFolder = new DeviceFolder();
using var laptopFolder = new DeviceFolder();
await using var phone = new OASISEdgeRuntime(phoneFolder.Options(server.AvatarId), server.CreateTransport());
await using var laptop = new OASISEdgeRuntime(laptopFolder.Options(server.AvatarId), server.CreateTransport());
var id = Guid.NewGuid();

await phone.Entities.SaveAsync(EdgeTestData.Note(id, "{\"text\":\"hello\"}"));
var pushed = await phone.SetConnectivityAsync(true);
var pulled = await laptop.SetConnectivityAsync(true);
var read = await laptop.Entities.LoadAsync<JsonElement>("note", id);

bool passed = !pushed.IsError && !pulled.IsError && read.Result != null &&
              read.Result.Entity.GetProperty("text").GetString() == "hello";
Console.WriteLine($"{(passed ? "PASS" : "FAIL")} offline write reaches the second device {pushed.Message} {pulled.Message}");
return passed ? 0 : 1;
