using System.Net;
using System.Net.Sockets;
using System.Text;

/// <summary>Passes every call on to the real local node. On request it fails the "which block is final?" call that follows a send.</summary>
internal sealed class RpcRelay : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly HttpClient _node;
    private volatile bool _failAfterSend, _sent;

    public Uri Endpoint { get; }
    /// <summary>How many calls were failed.</summary>
    public int Failed;

    public RpcRelay(Uri node)
    {
        _node = new HttpClient { BaseAddress = node };
        var free = new TcpListener(IPAddress.Loopback, 0);
        free.Start();
        Endpoint = new Uri("http://127.0.0.1:" + ((IPEndPoint)free.LocalEndpoint).Port + "/");
        free.Stop();
        _listener.Prefixes.Add(Endpoint.ToString());
        _listener.Start();
        _ = ListenAsync();
    }

    public void FailFinalityAfterSend(bool on) { _sent = false; _failAfterSend = on; }

    private async Task ListenAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext call;
            try { call = await _listener.GetContextAsync(); }
            catch (Exception error) when (error is HttpListenerException or ObjectDisposedException) { return; }
            _ = AnswerAsync(call);
        }
    }

    private async Task AnswerAsync(HttpListenerContext call)
    {
        try
        {
            using var reader = new StreamReader(call.Request.InputStream, Encoding.UTF8);
            var body = await reader.ReadToEndAsync();
            if (_failAfterSend && _sent && body.Contains("\"finalized\"", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref Failed);
                call.Response.StatusCode = 503;
                return;
            }
            using var answer = await _node.PostAsync("", new StringContent(body, Encoding.UTF8, "application/json"));
            if (body.Contains("eth_sendRawTransaction", StringComparison.Ordinal)) _sent = true;
            var bytes = await answer.Content.ReadAsByteArrayAsync();
            call.Response.StatusCode = (int)answer.StatusCode;
            call.Response.ContentType = "application/json";
            call.Response.ContentLength64 = bytes.Length;
            await call.Response.OutputStream.WriteAsync(bytes);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("RPC relay: " + error.Message);
            try { call.Response.StatusCode = 502; } catch (InvalidOperationException) { } // The answer had already started.
        }
        finally { call.Response.Close(); }
    }

    public void Dispose() { _listener.Close(); _node.Dispose(); }
}
