using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Web7SignalPurge.TestHarness;

/// <summary>
/// The real script, dry run only (it never passes --apply), against the OASIS DNA named by OASIS_WEB7_PURGE_DNA.
/// That DNA may only name MongoDB servers on this machine.
/// </summary>
public static class DryRun
{
    public static async Task RunAsync()
    {
        string dna = Environment.GetEnvironmentVariable("OASIS_WEB7_PURGE_DNA") is { Length: > 0 } path && File.Exists(path)
            ? Path.GetFullPath(path)
            : throw new InvalidOperationException("OASIS_WEB7_PURGE_DNA must name a test OASIS_DNA.json that uses a local MongoDB.");
        string text = File.ReadAllText(dna);
        if (text.Contains("mongodb+srv", StringComparison.OrdinalIgnoreCase) ||
            Regex.IsMatch(text, @"mongodb://(?:[^/""@]*@)?(?!localhost\b|127\.0\.0\.1\b|\[::1\])", RegexOptions.IgnoreCase))
            throw new InvalidOperationException("The DNA names a MongoDB that is not on this machine.");

        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Web7SignalPurge.dll"));
        start.ArgumentList.Add(dna);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        string error = await process.StandardError.ReadToEndAsync();
        string result = await output;
        await process.WaitForExitAsync();

        if (process.ExitCode != 0)
            throw new InvalidOperationException($"exit {process.ExitCode}: {error}");
        if (!Regex.IsMatch(result, @"Dry run: \d+ session\(s\), \d+ to delete, 0 deleted, 0 failed"))
            throw new InvalidOperationException("unexpected dry run report: " + result);
    }
}
