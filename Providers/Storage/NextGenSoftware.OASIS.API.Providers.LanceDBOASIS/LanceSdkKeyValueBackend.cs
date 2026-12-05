using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.LanceDBOASIS;

/// <summary>One owned, serialized SDK session. No cloud-API or in-memory substitution on failure.</summary>
internal sealed class LanceSdkKeyValueBackend : IKeyValueBackend, IDisposable
{
    private const string Frame = "@@OASIS-LANCE@@";
    private readonly string _directory;
    private readonly bool _readOnly;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Process _process;
    private long _nextId;
    private bool _disposed;
    internal int? WorkerProcessId => _process is { HasExited: false } ? _process.Id : null;

    public LanceSdkKeyValueBackend(string directory, bool readOnly = false)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory))
            throw new ArgumentException("An explicit persistent absolute LanceDB directory is required.", nameof(directory));
        _directory = Path.GetFullPath(directory);
        _readOnly = readOnly;
    }

    private async Task<JsonElement> Invoke(string operation, object args, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(30));
            if (_process == null)
            {
                if (_readOnly && !Directory.Exists(_directory))
                    throw new DirectoryNotFoundException("The owned LanceDB dataset is missing.");
                var bridge = Path.Combine(AppContext.BaseDirectory, "LanceDbSdkBridge", "worker.mjs");
                if (!File.Exists(bridge)) throw new FileNotFoundException("The packaged LanceDB SDK bridge is missing.", bridge);
                var start = new ProcessStartInfo("node") { UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    WorkingDirectory = Path.GetDirectoryName(bridge) };
                start.ArgumentList.Add(bridge);
                _process = Process.Start(start) ?? throw new InvalidOperationException("The LanceDB SDK worker did not start.");
                // Drain SDK/runtime diagnostics; request failures travel in correlated, data-free error frames.
                _process.ErrorDataReceived += (_, _) => { };
                _process.BeginErrorReadLine();
                await Send("init", new { directory = _directory, table = LanceDBOASIS.RecordTable, readOnly = _readOnly }, deadline.Token).ConfigureAwait(false);
            }
            return await Send(operation, args, deadline.Token).ConfigureAwait(false);
        }
        catch
        {
            Stop();
            throw;
        }
        finally { _gate.Release(); }
    }

    private async Task<JsonElement> Send(string operation, object args, CancellationToken ct)
    {
        var id = Interlocked.Increment(ref _nextId);
        var request = JsonSerializer.Serialize(new { id, operation, args });
        if (Encoding.UTF8.GetByteCount(request) > 2 * 1024 * 1024) throw new InvalidDataException("LanceDB request exceeds its frame budget.");
        await _process.StandardInput.WriteLineAsync(request.AsMemory(), ct).ConfigureAwait(false);
        await _process.StandardInput.FlushAsync(ct).ConfigureAwait(false);
        var diagnosticBytes = 0;
        while (true)
        {
            var line = await _process.StandardOutput.ReadLineAsync(ct).ConfigureAwait(false);
            if (line == null) throw new IOException("The LanceDB SDK worker ended before its acknowledgement.");
            if (Encoding.UTF8.GetByteCount(line) > 8 * 1024 * 1024) throw new InvalidDataException("LanceDB reply exceeds its frame budget.");
            if (!line.StartsWith(Frame, StringComparison.Ordinal))
            {
                diagnosticBytes += Encoding.UTF8.GetByteCount(line);
                if (diagnosticBytes > 65536) throw new InvalidDataException("Unexpected LanceDB worker output exceeds its budget.");
                continue;
            }
            using var doc = JsonDocument.Parse(line[Frame.Length..]);
            var root = doc.RootElement;
            if (root.GetProperty("id").GetInt64() != id) throw new InvalidDataException("LanceDB SDK replied out of order.");
            if (!root.GetProperty("ok").GetBoolean())
                throw new InvalidOperationException("Official LanceDB SDK " + operation + " failed (" + root.GetProperty("errorType").GetString() + ").");
            return root.GetProperty("result").Clone();
        }
    }

    public async Task VerifyAsync(CancellationToken cancellationToken = default)
    { await Invoke("verify", new { }, cancellationToken).ConfigureAwait(false); }

    public async Task<string> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        var value = await Invoke("get", new { key }, cancellationToken).ConfigureAwait(false);
        return value.ValueKind == JsonValueKind.Null ? null : value.GetString();
    }

    public async Task PutAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        if (Encoding.UTF8.GetByteCount(value) > LanceCloudKeyValueBackend.MaximumValueBytes)
            throw new InvalidDataException("LanceDB value exceeds1MiB.");
        await Invoke("put", new { key, value }, cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    { await Invoke("delete", new { key }, cancellationToken).ConfigureAwait(false); }

    public async Task<System.Collections.Generic.IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken = default)
    {
        var value = await Invoke("list", new { prefix }, cancellationToken).ConfigureAwait(false);
        var keys = JsonSerializer.Deserialize<string[]>(value.GetRawText()) ?? throw new InvalidDataException("LanceDB list is not a key array.");
        if (Array.Exists(keys, key => !key.StartsWith(prefix, StringComparison.Ordinal)) ||
            new System.Collections.Generic.HashSet<string>(keys, StringComparer.Ordinal).Count != keys.Length)
            throw new InvalidDataException("LanceDB returned an invalid prefix projection.");
        return keys;
    }


    internal string NativeDirectory => _directory;

    internal Task<JsonElement> ListApplicationTablesAsync(CancellationToken cancellationToken)
    {
        RequireApplicationDatabase();
        return Invoke("nativeSources", new { }, cancellationToken);
    }

    internal Task<JsonElement> ReadApplicationPageAsync(string name, string after, int size,
        CancellationToken cancellationToken)
    {
        RequireApplicationDatabase();
        return Invoke("nativePage", new { name, after, size }, cancellationToken);
    }

    private void RequireApplicationDatabase()
    {
        if (!Directory.Exists(_directory))
            throw new DirectoryNotFoundException("Configure the directory of an existing LanceDB application database.");
    }

    private void Stop()
    {
        var process = _process;
        if (process == null) return;
        if (!process.HasExited)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) when (process.HasExited) { /* Exit raced the kill; exit is checked below. */ }
            if (!process.WaitForExit(10000)) throw new TimeoutException("The owned LanceDB SDK worker did not exit.");
        }
        _process = null;
        process.Dispose();
    }

    internal async Task CloseSessionAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_process == null) return;
            _process.StandardInput.Close();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try { await _process.WaitForExitAsync(timeout.Token).ConfigureAwait(false); }
            catch (OperationCanceledException)
            { Stop(); throw new TimeoutException("Graceful LanceDB SDK shutdown exceeded its deadline."); }
            var exitCode = _process.ExitCode;
            _process.Dispose();
            _process = null;
            if (exitCode != 0) throw new IOException("The LanceDB SDK worker failed to close cleanly.");
        }
        finally { _gate.Release(); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        CloseSessionAsync().GetAwaiter().GetResult();
        _disposed = true;
        _gate.Dispose();
    }
}
