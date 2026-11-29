using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

/// <summary>
/// Runs the local Holochain conductor only while HoloOASIS is being used: the first lease starts it, and it stops
/// after the idle period with no lease. Same settings and SIDECAR log lines as the other sandbox sidecars.
/// </summary>
internal sealed class HoloOasisOnDemand : IDisposable
{
    public const string Name = "HoloOASIS";
    private readonly Func<CancellationToken, Task> start;
    private readonly Func<Task> stop;
    private readonly TimeSpan idle;
    private readonly Func<DateTime> now;
    private readonly Action<string> log;
    private readonly SemaphoreSlim gate = new(1, 1);
    private Timer timer;
    private int active;
    private bool running, starting;
    private DateTime lastUsed, startedAt;

    /// <summary>The node's instance, or null when the conductor is not run on demand.</summary>
    public static HoloOasisOnDemand Current { get; set; }

    public HoloOasisOnDemand(Func<CancellationToken, Task> start, Func<Task> stop, TimeSpan idle,
        Func<DateTime> now = null, Action<string> log = null)
    {
        this.start = start;
        this.stop = stop;
        this.idle = idle;
        this.now = now ?? (() => DateTime.UtcNow);
        this.log = log ?? Console.WriteLine;
    }

    /// <summary>Reads OASIS.Sandbox.Sidecars from the DNA. Null when on-demand is off or HoloOASIS is always on.</summary>
    public static TimeSpan? IdlePeriod(string dnaJson)
    {
        if (string.IsNullOrWhiteSpace(dnaJson)) return null;
        using var document = JsonDocument.Parse(dnaJson);
        if (!document.RootElement.TryGetProperty("OASIS", out var oasis) || !oasis.TryGetProperty("Sandbox", out var sandbox)
            || !sandbox.TryGetProperty("Sidecars", out var settings)
            || !settings.TryGetProperty("OnDemand", out var onDemand) || onDemand.ValueKind != JsonValueKind.True) return null;
        var alwaysOn = settings.TryGetProperty("AlwaysOn", out var names) ? names.GetString() ?? "" : "";
        if (alwaysOn.Split(',', StringSplitOptions.TrimEntries).Contains(Name)) return null;
        var minutes = settings.TryGetProperty("IdleMinutes", out var value) ? value.GetInt32() : 10;
        if (minutes < 2) throw new InvalidOperationException("OASIS.Sandbox.Sidecars.IdleMinutes must be at least 2.");
        return TimeSpan.FromMinutes(minutes);
    }

    public void BeginSweeping() => timer ??= new Timer(_ => _ = SweepAsync(), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));

    /// <summary>Starts the conductor if it is stopped and keeps it running until <see cref="Release"/>.</summary>
    public async Task AcquireAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (!running)
            {
                var began = now();
                starting = true;
                log($"SIDECAR start name={Name} reason=first-use");
                try { await start(cancellationToken); }
                catch (Exception error)
                {
                    log($"SIDECAR failure name={Name} startupMs={(long)(now() - began).TotalMilliseconds} error={error.Message}");
                    throw;
                }
                finally { starting = false; }
                running = true;
                startedAt = now();
                log($"SIDECAR ready name={Name} startupMs={(long)(startedAt - began).TotalMilliseconds}");
            }
            active++;
            lastUsed = now();
        }
        finally { gate.Release(); }
    }

    public void Release()
    {
        Interlocked.Decrement(ref active);
        lastUsed = now();
    }

    public async Task SweepAsync()
    {
        if (!await gate.WaitAsync(0)) return;
        try
        {
            if (!running || Volatile.Read(ref active) > 0 || now() - lastUsed < idle) return;
            await stop();
            running = false;
            log($"SIDECAR stop name={Name} reason=idle");
        }
        catch (Exception error) { log($"SIDECAR failure name={Name} reason=idle error={error.Message}"); }
        finally { gate.Release(); }
    }

    public object Status() => new
    {
        name = Name,
        state = starting ? "starting" : running ? "running" : "stopped",
        alwaysOn = false,
        activeRequests = Volatile.Read(ref active),
        lastUsed = lastUsed == default ? (DateTime?)null : lastUsed,
        uptimeSeconds = running ? (long)(now() - startedAt).TotalSeconds : 0
    };

    public void Dispose() => timer?.Dispose();
}
