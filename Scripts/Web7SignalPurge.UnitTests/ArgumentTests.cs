using System.Diagnostics;
using Xunit;

namespace Web7SignalPurge.UnitTests;

public sealed class ArgumentTests
{
    [Theory]
    [InlineData("")]
    [InlineData("dna.json --delete")]
    [InlineData("dna.json --apply extra")]
    public async Task BadArgumentsExitWithUsageBeforeOasisBoots(string arguments)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardError = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Web7SignalPurge.dll"));
        foreach (string argument in arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries)) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        string error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        Assert.Equal(2, process.ExitCode);
        Assert.Contains("Usage: Web7SignalPurge", error);
    }
}
