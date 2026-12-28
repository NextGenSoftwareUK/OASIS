using System.Diagnostics;
using Xunit;

namespace SubscriptionLedger.Migration.UnitTests;

public sealed class ArgumentTests
{
    private static async Task<(int Code, string Error)> Run(string? key, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardError = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "SubscriptionLedger.Migration.dll"));
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        if (key == null) start.Environment.Remove("SUBSCRIPTION_MIGRATION_APPROVAL_KEY");
        else start.Environment["SUBSCRIPTION_MIGRATION_APPROVAL_KEY"] = key;
        using var process = Process.Start(start)!;
        string error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, error);
    }

    [Fact]
    public async Task AnythingButSignPrintsUsage()
    {
        var (code, error) = await Run(new string('k', 32), "verify", "a.json", "b.json");
        Assert.NotEqual(0, code);
        Assert.Contains("-- sign", error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("too-short")]
    public async Task AWeakOrMissingKeySignsNothing(string? key)
    {
        string output = Path.Combine(Path.GetTempPath(), "ledger-" + Guid.NewGuid().ToString("N") + ".json");
        var (code, error) = await Run(key, "sign", "missing.json", output);
        Assert.NotEqual(0, code);
        Assert.Contains("at least 32 bytes", error);
        Assert.False(File.Exists(output));
    }
}
