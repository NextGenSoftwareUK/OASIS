using NextGenSoftware.OASIS.ONET;
using OASIS.TestSupport;

// A device discovers a hosted node in a registry and syncs through it over loopback TCP. Signed: Tess (Claude).
var network = new TcpOnetNetwork();
using var registryNode = new TcpOnetNode(network);
using var host = new TcpOnetNode(network);
using var phoneNode = new TcpOnetNode(network);
var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30)).Token;
_ = new ONETCapabilityRegistry(registryNode.Endpoint);
var feed = new HostedSyncFeed();
host.ServeSync(feed);

var published = await new ONETCapabilityPublisher(host.Endpoint, registryNode.LocalNodeId).PublishAsync(
    await host.AdvertiseAsync(ONETNodeProfile.Full, DateTime.UtcNow, "hyperdrive-sync-v3"), timeout);
Console.WriteLine($"{(published.IsError ? "FAIL" : "PASS")} host publishes its lease {published.Message}");

using var phone = new EdgeDevice(Guid.NewGuid(), new ONETHyperDriveSyncTransport(phoneNode.Endpoint,
    new ONETCapabilityDirectoryClient(phoneNode.Endpoint, registryNode.LocalNodeId),
    new ONETCapabilityQuery { Service = "hyperdrive-sync-v3" }));
await phone.WriteAsync(Guid.NewGuid(), Guid.Empty, "{}");
var cycle = await phone.Coordinator.SynchronizeOnceAsync(cancellationToken: timeout);
bool synced = !cycle.IsError && await phone.PendingAsync() == 0 && feed.ChangeCount == 1;
Console.WriteLine($"{(synced ? "PASS" : "FAIL")} device syncs through the discovered host {cycle.Message}");

return !published.IsError && synced ? 0 : 1;
