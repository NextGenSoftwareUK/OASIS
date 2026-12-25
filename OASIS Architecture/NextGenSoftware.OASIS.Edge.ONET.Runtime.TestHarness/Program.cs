using NextGenSoftware.OASIS.Edge.ONET.Runtime;
using OASIS.TestSupport;

// An Edge ONODE starts against a hosted node and syncs one write. Signed: Tess (Claude).
using var server = new LoopbackHostedSyncServer();
var network = new TcpOnetNetwork();
using var host = await HostedOnetNode.StartAsync(network, server.Feed);
using var node = new TcpOnetNode(network);
using var folder = new DeviceFolder();
await using var runtime = new OASISEdgeOnetRuntime(folder.Options(server.AvatarId), node, host.Node.LocalNodeId,
    server.CreateTransport());
await runtime.EdgeRuntime.Entities.SaveAsync(EdgeTestData.Note(Guid.NewGuid(), "{}"));

var started = await runtime.StartAsync(new NodeIdentity(node), new SwitchableConnectivity(true));
bool passed = !started.IsError && server.Feed.ChangeCount == 1;
Console.WriteLine($"{(passed ? "PASS" : "FAIL")} edge ONODE starts and syncs {started.Message}");
return passed ? 0 : 1;
