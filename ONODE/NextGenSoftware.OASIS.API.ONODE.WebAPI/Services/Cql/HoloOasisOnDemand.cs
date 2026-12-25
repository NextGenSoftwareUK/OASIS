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
    private readonly Func<bool> isAlive;
    private readonly Func<Task<bool>> isNeeded;
    private readonly TimeSpan idle;
    private readonly Func<DateTime> now;
    private readonly Action<string> log;
    private readonly SemaphoreSlim gate = new(1, 1);
    private Timer timer;
    private int active;
    private bool running, starting;
    private DateTime lastUsed, startedAt;
    private long? startupSeconds;

    /// <summary>The node's instance, or null when the conductor is not run on demand.</summary>
    public static HoloOasisOnDemand Current { get; set; }

    /// <summary>What to tell people waiting for a start, when there is something to say.</summary>
    public Func<string> StartingMessage { get; init; }

    public HoloOasisOnDemand(Func<CancellationToken, Task> start, Func<Task> stop, TimeSpan idle,
        Func<DateTime> now = null, Action<string> log = null, Func<bool> isAlive = null,
        Func<Task<bool>> isNeeded = null)
    {
        this.start = start;
        this.stop = stop;
        this.idle = idle;
        this.now = now ?? (() => DateTime.UtcNow);
        this.log = log ?? Console.WriteLine;
        this.isAlive = isAlive ?? (() => true);
        this.isNeeded = isNeeded ?? (() => Task.FromResult(false));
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
            if (running && !isAlive())
            {
                // It crashed or was killed. Without this it would look started for as long as anyone kept using it.
                log($"SIDECAR crash name={Name}");
                running = false;
                await stop();
            }
            if (!running)
            {
                var began = now();
                starting = true;
                log($"SIDECAR start name={Name} reason=first-use");
                try { await start(CancellationToken.None); }      // others may be waiting for it, so one caller leaving must not stop it half-way
                catch (Exception error)
                {
                    log($"SIDECAR failure name={Name} startupMs={(long)(now() - began).TotalMilliseconds} error={error.Message}");
                    throw;
                }
                finally { starting = false; }
                running = true;
                startedAt = now();
                startupSeconds = (long)(startedAt - began).TotalSeconds;
                log($"SIDECAR ready name={Name} startupMs={(long)(startedAt - began).TotalMilliseconds}");
            }
            active++;
            lastUsed = now();
        }
        finally { gate.Release(); }
    }

    /// <summary>
    /// For background work: keeps a running conductor running until the answer is disposed. It neither starts one nor counts as use,
    /// so polling cannot keep the conductor awake. Null when it is not running.
    /// </summary>
    public IDisposable TryHold()
    {
        if (!gate.Wait(0)) return null;       // starting or stopping
        try
        {
            if (!running || !isAlive()) return null;
            Interlocked.Increment(ref active);
            return new Hold(this);
        }
        finally { gate.Release(); }
    }

    private sealed class Hold(HoloOasisOnDemand owner) : IDisposable
    {
        private HoloOasisOnDemand owner = owner;
        public void Dispose() { if (Interlocked.Exchange(ref owner, null) is { } held) Interlocked.Decrement(ref held.active); }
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
            if (await isNeeded()) return;       // another process still has apps on it, and removes them when it stops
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
        state = starting ? "starting" : running && isAlive() ? "running" : "stopped",
        alwaysOn = false,
        activeRequests = Volatile.Read(ref active),
        lastUsed = lastUsed == default ? (DateTime?)null : lastUsed,
        startupSeconds,
        uptimeSeconds = running ? (long)(now() - startedAt).TotalSeconds : 0,
        message = starting ? StartingMessage?.Invoke() : null
    };

    public void Dispose() => timer?.Dispose();
}
