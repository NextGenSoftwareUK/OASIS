#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.Providers.TestSupport;

/// <summary>
/// A minimal HTTP/1.1 server on 127.0.0.1 for provider tests: it records every request (method, raw target as sent on the
/// request line, body) and answers each with the response the test chose. Nothing leaves the machine.
/// </summary>
internal sealed class LocalHttpRecorder : IDisposable
{
    internal sealed record Request(string Method, string Target, string Body);

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Func<Request, (int Status, string Json)> _respond;

    public ConcurrentQueue<Request> Requests { get; } = new();

    /// <summary>The base address, for example http://127.0.0.1:50123 (no trailing slash).</summary>
    public string Url { get; }

    public LocalHttpRecorder(Func<Request, (int Status, string Json)>? respond = null)
    {
        _respond = respond ?? (_ => (200, "{}"));
        _listener.Start();
        Url = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
        _ = Task.Run(AcceptAsync);
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) { return; }
            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            var stream = client.GetStream();
            var buffer = new List<byte>();
            var chunk = new byte[8192];
            int headerEnd;
            while ((headerEnd = IndexOfHeaderEnd(buffer)) < 0)
            {
                int read = await stream.ReadAsync(chunk).ConfigureAwait(false);
                if (read == 0) return;
                buffer.AddRange(chunk.AsSpan(0, read).ToArray());
            }
            var head = Encoding.ASCII.GetString(buffer.GetRange(0, headerEnd).ToArray()).Split("\r\n");
            var requestLine = head[0].Split(' ');
            int length = head.Where(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                .Select(line => int.Parse(line.Substring(15).Trim())).FirstOrDefault();
            while (buffer.Count < headerEnd + 4 + length)
            {
                int read = await stream.ReadAsync(chunk).ConfigureAwait(false);
                if (read == 0) break;
                buffer.AddRange(chunk.AsSpan(0, read).ToArray());
            }
            var request = new Request(requestLine[0], requestLine[1],
                Encoding.UTF8.GetString(buffer.Skip(headerEnd + 4).Take(length).ToArray()));
            Requests.Enqueue(request);
            var (status, json) = _respond(request);
            var payload = Encoding.UTF8.GetBytes(json);
            var header = Encoding.ASCII.GetBytes(
                $"HTTP/1.1 {status} {(status < 400 ? "OK" : "Error")}\r\nContent-Type: application/json\r\nContent-Length: {payload.Length}\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(header).ConfigureAwait(false);
            await stream.WriteAsync(payload).ConfigureAwait(false);
        }
    }

    private static int IndexOfHeaderEnd(List<byte> buffer)
    {
        for (int i = 3; i < buffer.Count; i++)
            if (buffer[i - 3] == '\r' && buffer[i - 2] == '\n' && buffer[i - 1] == '\r' && buffer[i] == '\n')
                return i - 3;
        return -1;
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        _stop.Dispose();
    }
}
