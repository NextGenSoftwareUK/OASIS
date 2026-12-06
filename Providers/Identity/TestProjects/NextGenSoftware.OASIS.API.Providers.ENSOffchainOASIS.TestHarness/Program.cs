using System;
using System.Threading.Tasks;
using System.Net;
using System.Net.Sockets;
using System.Text;

// End-to-end harness: ENSOffchainOASIS resolves an ENS name over real HTTP against a web3.bio-shaped gateway that the harness
// starts on loopback (the public gateway is outside the CI sandbox). Optional argument: another gateway base URL.
// Signed: Tess (Claude).
string baseUrl;
HttpListener listener = null;
if (args.Length > 0) baseUrl = args[0];
else
{
    var probe = new TcpListener(IPAddress.Loopback, 0);
    probe.Start();
    var port = ((IPEndPoint)probe.LocalEndpoint).Port;
    probe.Stop();
    baseUrl = $"http://127.0.0.1:{port}/";
    listener = new HttpListener();
    listener.Prefixes.Add(baseUrl);
    listener.Start();
    _ = Task.Run(async () =>
    {
        while (listener.IsListening)
        {
            HttpListenerContext c;
            try { c = await listener.GetContextAsync(); } catch { return; }
            var known = c.Request.Url.AbsolutePath is "/ns/ens/vitalik.eth";
            var body = known ? "{\"identity\":\"vitalik.eth\",\"displayName\":\"Vitalik\",\"address\":\"0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045\",\"platform\":\"ens\"}" : "{}";
            c.Response.StatusCode = known ? 200 : 404;
            var bytes = Encoding.UTF8.GetBytes(body);
            await c.Response.OutputStream.WriteAsync(bytes);
            c.Response.Close();
        }
    });
}

var provider = new NextGenSoftware.OASIS.API.Providers.ENSOffchainOASIS.ENSOffchainOASIS(new Uri(baseUrl));
var activated = await provider.ActivateProviderAsync();
if (activated.IsError || !activated.Result) { Console.Error.WriteLine("FAIL activate: " + activated.Message); return 1; }
var loaded = await provider.LoadAvatarByProviderKeyAsync("vitalik.eth");
if (loaded.IsError || loaded.Result == null || loaded.Result.Username != "vitalik.eth" || loaded.Result.FirstName != "Vitalik")
{ Console.Error.WriteLine("FAIL load: " + loaded.Message); return 2; }
var missing = await provider.LoadAvatarByProviderKeyAsync("nobody.eth");
if (!missing.IsError) { Console.Error.WriteLine("FAIL: unknown name should be an error"); return 3; }
Console.WriteLine("PASS: activated, resolved vitalik.eth over HTTP and reported an unknown name as an error");
listener?.Stop();
return 0;
