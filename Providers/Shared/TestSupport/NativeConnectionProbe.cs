#nullable enable
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.Providers.TestSupport;

/// <summary>
/// An in-process stand-in for the network a native import reader connects over: a TCP listener on 127.0.0.1 that counts
/// and closes the connections it receives, and answers for <see cref="NativeConnectionGuard"/> lookups of one test name
/// (the system resolver never knows that name). The answers are used in order and the last one repeats, so a test can make
/// a name resolve to a public address first and to the listener afterwards. Disposing restores the guard.
/// </summary>
internal sealed class NativeConnectionProbe : IDisposable
{
    /// <summary>A public address in documentation space; nothing is ever sent there by these tests.</summary>
    public static readonly IPAddress PublicAddress = IPAddress.Parse("203.0.113.7");

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _previousResolver;
    private readonly bool? _previousAllowPrivate;
    private readonly IReadOnlyList<IPAddress[]> _answers;
    private readonly List<string> _lookups = new();
    private int _connections;

    /// <summary>A name in the reserved .invalid domain: only the probe resolves it.</summary>
    public string Host { get; }

    public int Port { get; }

    /// <summary>Connections the listener accepted.</summary>
    public int Connections => Volatile.Read(ref _connections);

    /// <summary>The names the guard looked up, in order.</summary>
    public IReadOnlyList<string> Lookups { get { lock (_lookups) return _lookups.ToArray(); } }

    private NativeConnectionProbe(string host, bool allowPrivate, IReadOnlyList<IPAddress[]> answers)
    {
        Host = host;
        _answers = answers;
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _previousResolver = NativeConnectionGuard.Resolver;
        _previousAllowPrivate = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = allowPrivate;
        NativeConnectionGuard.Resolver = Resolve;
        _ = AcceptAsync();
    }

    /// <summary>
    /// The guard is off (private addresses allowed) and the test name resolves to the listener: a reader that connects to
    /// what the guard resolved reaches the listener; a reader that lets its driver look the name up again does not.
    /// </summary>
    public static NativeConnectionProbe ResolvingToListener(string host = "pinned.oasis-probe.invalid") =>
        new(host, allowPrivate: true, new[] { new[] { IPAddress.Loopback } });

    /// <summary>The guard is on and the test name answers with a public address first and with the listener afterwards.</summary>
    public static NativeConnectionProbe PublicThenLoopback(string host = "rebind.oasis-probe.invalid") =>
        new(host, allowPrivate: false, new[] { new[] { PublicAddress }, new[] { IPAddress.Loopback } });

    private Task<IPAddress[]> Resolve(string host, CancellationToken cancellationToken)
    {
        if (!string.Equals(host, Host, StringComparison.OrdinalIgnoreCase))
            throw new SocketException((int)SocketError.HostNotFound);
        lock (_lookups)
        {
            _lookups.Add(host);
            return Task.FromResult(_answers[Math.Min(_lookups.Count, _answers.Count) - 1]);
        }
    }

    private async Task AcceptAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
                Interlocked.Increment(ref _connections);
                client.Dispose();
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        catch (SocketException) { }
    }

    /// <summary>Waits briefly for a connection the client opened just before it gave up to be counted.</summary>
    public async Task<int> ConnectionsAfterSettlingAsync()
    {
        for (var attempt = 0; attempt < 40 && Connections == 0; attempt++) await Task.Delay(50).ConfigureAwait(false);
        return Connections;
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        NativeConnectionGuard.Resolver = _previousResolver;
        NativeConnectionGuard.AllowPrivateOverride = _previousAllowPrivate;
        _stop.Dispose();
    }
}
