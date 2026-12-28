using System.Net;
using System.Net.Sockets;
using System.Text;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.ProviderCoverage;

/// <summary>A real HTTP server on 127.0.0.1; each test answers in the wire format of the engine it stands for.</summary>
internal sealed class LoopbackServer : IDisposable
{
    public sealed record Reply(int Status, string Json, string? ContentRange = null);

    private readonly HttpListener _listener = new();

    public string Url { get; }

    public LoopbackServer(Func<HttpListenerRequest, string, Reply> answer)
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        Url = $"http://127.0.0.1:{((IPEndPoint)probe.LocalEndpoint).Port}";
        probe.Stop();
        _listener.Prefixes.Add(Url + "/");
        _listener.Start();
        _ = Task.Run(async () =>
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try { context = await _listener.GetContextAsync(); }
                catch (Exception) when (!_listener.IsListening) { return; }

                Reply reply;
                try
                {
                    using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
                    reply = answer(context.Request, await reader.ReadToEndAsync());
                }
                catch (Exception error) { reply = new Reply(500, System.Text.Json.JsonSerializer.Serialize(new { error = error.Message })); }

                var bytes = Encoding.UTF8.GetBytes(reply.Json);
                context.Response.StatusCode = reply.Status;
                context.Response.ContentType = "application/json";
                if (reply.ContentRange != null) context.Response.AddHeader("Content-Range", reply.ContentRange);
                context.Response.ContentLength64 = bytes.Length;
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.Close();
            }
        });
    }

    public void Dispose()
    {
        _listener.Stop();
        _listener.Close();
    }
}
