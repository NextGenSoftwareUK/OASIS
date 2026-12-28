using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks;

/// <summary>
/// A loopback pass-through in front of MongoDB that measures how long at least one command is waiting for its reply, and
/// lists the commands. It changes no bytes and needs nothing from the code being measured. Driver monitoring (hello) is
/// not counted.
/// </summary>
internal sealed class DatabaseMeter
{
    private readonly object gate = new();
    private readonly HashSet<(int Connection, int Request)> waiting = new();
    private readonly List<string> commands = new();
    private long since, busy;
    private int connections;

    public static DatabaseMeter Start(int listen, int server)
    {
        var meter = new DatabaseMeter();
        var listener = new TcpListener(IPAddress.Loopback, listen);
        listener.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                var client = await listener.AcceptTcpClientAsync();
                var upstream = new TcpClient();
                await upstream.ConnectAsync(IPAddress.Loopback, server);
                client.NoDelay = upstream.NoDelay = true;
                int id = Interlocked.Increment(ref meter.connections);
                _ = meter.Pump(client.GetStream(), upstream.GetStream(), id, true);
                _ = meter.Pump(upstream.GetStream(), client.GetStream(), id, false);
            }
        });
        return meter;
    }

    public void Reset() { lock (gate) { commands.Clear(); busy = 0; since = Stopwatch.GetTimestamp(); } }

    public (double Milliseconds, string[] Commands) Read()
    {
        lock (gate) return (busy * 1000.0 / Stopwatch.Frequency, commands.ToArray());
    }

    private async Task Pump(NetworkStream from, NetworkStream to, int connection, bool fromClient)
    {
        var header = new byte[16];
        try
        {
            while (true)
            {
                await from.ReadExactlyAsync(header);
                var message = new byte[BinaryPrimitives.ReadInt32LittleEndian(header)];
                header.CopyTo(message, 0);
                await from.ReadExactlyAsync(message.AsMemory(16));
                if (fromClient) Sent(connection, message); else Answered(connection, message);
                await to.WriteAsync(message);
            }
        }
        catch (Exception e) when (e is IOException or EndOfStreamException or ObjectDisposedException or SocketException) { }
    }

    private void Sent(int connection, byte[] message)
    {
        // OP_MSG: header, flags, then a body section whose first element names the command and its collection.
        if (BinaryPrimitives.ReadInt32LittleEndian(message.AsSpan(12)) != 2013 || message[20] != 0) return;
        if ((message[16] & 2) != 0) return; // no reply follows
        int at = 25;
        byte type = message[at++];
        int end = Array.IndexOf(message, (byte)0, at);
        string name = Encoding.UTF8.GetString(message, at, end - at);
        if (name is "hello" or "isMaster" or "ismaster" or "ping" or "endSessions") return;
        string target = type == 2 ? Encoding.UTF8.GetString(message, end + 5, BinaryPrimitives.ReadInt32LittleEndian(message.AsSpan(end + 1)) - 1) : "";
        lock (gate)
        {
            commands.Add((name + " " + target).Trim());
            if (waiting.Count == 0) since = Stopwatch.GetTimestamp();
            waiting.Add((connection, BinaryPrimitives.ReadInt32LittleEndian(message.AsSpan(4))));
        }
    }

    private void Answered(int connection, byte[] message)
    {
        lock (gate)
            if (waiting.Remove((connection, BinaryPrimitives.ReadInt32LittleEndian(message.AsSpan(8)))) && waiting.Count == 0)
                busy += Stopwatch.GetTimestamp() - since;
    }
}
