using System.Net;
using System.Net.Sockets;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.Web8.Core.Enums;
using NextGenSoftware.OASIS.Web8.Core.Managers;
using NextGenSoftware.OASIS.Web8.Core.Models;

// WEB8 end to end on a real LocalFileOASIS store in a temporary folder: nodes, links, routing and a real relay to an HTTP
// listener on this machine (allowed because this harness's DNA allows development endpoints). Nothing leaves the machine.
Console.WriteLine("WEB8 Core Test Harness");
DirectoryInfo folder = Directory.CreateTempSubdirectory("oasis-web8-harness-");
OASISDNA dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { StorageProviders = new StorageProviderSettings(), Web8 = new Web8Settings { AllowDevelopmentMeshEndpoints = true } } };
NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNA = dna;
LocalFileOASIS store = new LocalFileOASIS(storageDirectory: folder.FullName);
using HttpListener listener = new HttpListener();
int failures = 0, relayed = 0;

void Check(bool ok, string what)
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {what}");
    if (!ok) failures++;
}

int FreePort()
{
    TcpListener probe = new TcpListener(IPAddress.Loopback, 0);
    probe.Start();
    int port = ((IPEndPoint)probe.LocalEndpoint).Port;
    probe.Stop();
    return port;
}

try
{
    Check(!(await store.ActivateProviderAsync()).IsError, "local store activates");
    ProviderManager.Instance.RegisterProvider(store);
    ProviderManager.Instance.SetAndActivateCurrentStorageProvider(store);

    string inbox = $"http://127.0.0.1:{FreePort()}/";
    listener.Prefixes.Add(inbox);
    listener.Start();
    _ = Task.Run(async () =>
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await listener.GetContextAsync(); } catch (Exception) when (!listener.IsListening) { return; }
            Interlocked.Increment(ref relayed);
            context.Response.StatusCode = 200;
            context.Response.Close();
        }
    });

    Guid alice = Guid.NewGuid(), bob = Guid.NewGuid();
    GalacticMeshManager aliceMesh = new GalacticMeshManager(store, alice, dna);
    GalacticMeshManager bobMesh = new GalacticMeshManager(store, bob, dna);

    var a1 = await aliceMesh.RegisterNodeAsync(new GalacticNode { Name = "alice-1", Type = NodeType.Gateway, EndpointUrl = inbox });
    var a2 = await aliceMesh.RegisterNodeAsync(new GalacticNode { Name = "alice-2", Type = NodeType.Relay, EndpointUrl = inbox });
    var b1 = await bobMesh.RegisterNodeAsync(new GalacticNode { Name = "bob-1", Type = NodeType.Relay, EndpointUrl = inbox });
    Check(!a1.IsError && !a2.IsError && !b1.IsError, "both avatars register nodes");
    Check(!(await aliceMesh.AddLinkAsync(a1.Result.Id, a2.Result.Id, 10)).IsError, "alice links her own nodes");
    Check(bobMesh.AddLinkAsync(a1.Result.Id, b1.Result.Id, 10).Result.ErrorCode == GalacticMeshManager.NodeForbiddenCode, "bob cannot link from alice's node");
    Check((await bobMesh.GetNodesAsync()).Result.Single(n => n.Id == a1.Result.Id).EndpointUrl == null, "bob does not see alice's endpoint");

    var sent = await aliceMesh.SendMessageAsync(new MeshMessage { SourceNodeId = a1.Result.Id, DestinationNodeId = a2.Result.Id, Payload = "{\"harness\":true}", Ttl = 4 });
    Check(!sent.IsError && sent.Result.Delivered && relayed == 1, "alice's message is relayed to her second node");
    Check(bobMesh.SendMessageAsync(new MeshMessage { SourceNodeId = a1.Result.Id, DestinationNodeId = a2.Result.Id, Ttl = 4 }).Result.ErrorCode == GalacticMeshManager.NodeForbiddenCode, "bob cannot send from alice's node");
}
finally
{
    listener.Close();
    ProviderManager.Instance.UnRegisterProvider(store);
    folder.Delete(true);
}

Console.WriteLine(failures == 0 ? "WEB8 harness passed" : $"WEB8 harness: {failures} check(s) failed");
return failures == 0 ? 0 : 1;
