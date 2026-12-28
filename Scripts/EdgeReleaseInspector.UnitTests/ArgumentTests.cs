using System.Diagnostics;
using Xunit;

namespace EdgeReleaseInspector.UnitTests;

/// <summary>The inspector is a top-level program, so its argument rules are checked by running it.</summary>
public sealed class ArgumentTests
{
    private static async Task<(int Code, string Error)> Run(params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardError = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "EdgeReleaseInspector.dll"));
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        string error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, error);
    }

    [Fact]
    public async Task TooFewArgumentsPrintsUsage()
    {
        var (code, error) = await Run("only.dll");
        Assert.NotEqual(0, code);
        Assert.Contains("Usage: EdgeReleaseInspector", error);
    }

    [Fact]
    public async Task UnknownProfileIsRefused()
    {
        var (code, error) = await Run("a.dll", "b.dll", "out", "sha", "Release", "Nonsense");
        Assert.NotEqual(0, code);
        Assert.Contains("Unknown Edge release profile", error);
    }

    [Fact]
    public async Task MissingAssembliesAreRefused()
    {
        string output = Path.Combine(Path.GetTempPath(), "edge-inspector-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (code, error) = await Run("missing-full.dll", "missing-edge.dll", output, "sha", "Release");
            Assert.NotEqual(0, code);
            Assert.Contains("must exist before report generation", error);
        }
        finally { if (Directory.Exists(output)) Directory.Delete(output, true); }
    }
}
