using System;
using OASIS.TestSupport;

// Two devices sync a note through a loopback host, over real HTTP and real SQLite. Signed: Tess (Claude).
int failures = 0;
void Check(string name, bool passed, string detail = null)
{
    Console.WriteLine($"{(passed ? "PASS" : "FAIL")} {name}{(passed || detail == null ? "" : ": " + detail)}");
    if (!passed) failures++;
}

using var server = new LoopbackHostedSyncServer();
using var phone = new EdgeDevice(server.AvatarId, server.CreateTransport());
using var laptop = new EdgeDevice(server.AvatarId, server.CreateTransport());
var note = Guid.NewGuid();

await phone.WriteAsync(note, Guid.Empty, "{\"text\":\"hello\"}");
server.Unavailable = true;
var offline = await phone.Coordinator.SynchronizeOnceAsync();
Check("offline sync keeps the change", offline.IsError && await phone.PendingAsync() == 1, offline.Message);

server.Unavailable = false;
var pushed = await phone.Coordinator.SynchronizeOnceAsync();
Check("reconnected device pushes", !pushed.IsError && await phone.PendingAsync() == 0, pushed.Message);

var pulled = await laptop.Coordinator.SynchronizeOnceAsync();
var received = await laptop.ReadAsync(note);
Check("second device pulls", !pulled.IsError && received?.PayloadJson == "{\"text\":\"hello\"}", pulled.Message);

return failures == 0 ? 0 : 1;
