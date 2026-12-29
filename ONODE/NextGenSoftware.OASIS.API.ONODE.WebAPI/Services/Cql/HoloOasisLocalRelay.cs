using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using IoFile = System.IO.File;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

/// <summary>Holochain's own bootstrap and relay server, listening on this computer only, for the offline hosted conductor.</summary>
internal sealed class HoloOasisLocalRelay : IDisposable
{
    private const string Release = "https://github.com/holochain/holochain/releases/download/holochain-" + HoloOasisDevelopmentConductor.HolochainVersion + "/";
    private readonly Process _process;

    private HoloOasisLocalRelay(Process process, string url) { _process = process; Url = url; }

    public string Url { get; }
    public bool IsRunning => !_process.HasExited;
    internal int ProcessId => _process.Id;

    public static async Task<HoloOasisLocalRelay> StartAsync(string folder, CancellationToken cancellationToken)
    {
        var program = await DownloadAsync(folder, cancellationToken);
        var url = $"http://127.0.0.1:{FreePort()}";
        var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in new[] { "--listen", url["http://".Length..], "--quic-bind-addr", $"127.0.0.1:{FreePort()}", "--max-entries-per-space", "1024" })
            start.ArgumentList.Add(argument);
        var relay = new HoloOasisLocalRelay(Process.Start(start), url);
        // Read and discarded, so a full pipe can never stall it.
        relay._process.BeginOutputReadLine();
        relay._process.BeginErrorReadLine();
        try
        {
            using var http = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(1) };
            for (var attempt = 0; attempt < 100 && relay.IsRunning; attempt++)
            {
                try
                {
                    using var health = await http.GetAsync(url + "/health", cancellationToken);
                    if (health.IsSuccessStatusCode) return relay;
                }
                catch (Exception error) when (error is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
                {
                    // Not listening yet.
                }
                await Task.Delay(100, cancellationToken);
            }
            throw new InvalidOperationException("The local Holochain relay did not start.");
        }
        catch
        {
            relay.Dispose();
            throw;
        }
    }

    private static async Task<string> DownloadAsync(string folder, CancellationToken cancellationToken)
    {
        var (asset, sha256) = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => ("kitsune2-bootstrap-srv-iroh-relay-x86_64-unknown-linux-gnu", "2c84fd371729e723e40cb5cb159281f456ab87bd22ee77a50cfab2bdb4a9c1f6"),
            Architecture.Arm64 => ("kitsune2-bootstrap-srv-iroh-relay-aarch64-unknown-linux-gnu", "53c01395f7d46508acac0ae414f94d0535b5a57cf8bba6dc4b586eff3f3bcba5"),
            var other => throw new PlatformNotSupportedException($"Holochain publishes no relay for {other}.")
        };
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, asset);
        if (!IoFile.Exists(path) || Sha256(path) != sha256)
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            var partial = path + ".partial";
            await IoFile.WriteAllBytesAsync(partial, await http.GetByteArrayAsync(Release + asset, cancellationToken), cancellationToken);
            if (Sha256(partial) != sha256)
            {
                IoFile.Delete(partial);
                throw new InvalidOperationException("The downloaded relay is not the one Holochain published: its SHA-256 is different.");
            }
            IoFile.Move(partial, path, overwrite: true);
        }
        if (!OperatingSystem.IsWindows())
            IoFile.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return path;
    }

    private static string Sha256(string path)
    {
        using var stream = IoFile.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public void Dispose()
    {
        if (!_process.HasExited)
        {
            _process.Kill();
            _process.WaitForExit(5000);
        }
        _process.Dispose();
    }
}
