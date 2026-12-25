using System.Diagnostics;
using Xunit;

namespace MongoReplicaSetCoordinator.UnitTests;

public sealed class ArgumentTests
{
    private static async Task<(int Code, string Error)> Run(params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardError = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "MongoReplicaSetCoordinator.dll"));
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        string error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, error);
    }

    [Fact]
    public async Task MissingConnectionStringPrintsUsage()
    {
        var (code, error) = await Run("init");
        Assert.Equal(2, code);
        Assert.Contains("Usage: MongoReplicaSetCoordinator", error);
    }

    [Fact]
    public async Task UnknownCommandIsRefusedWithoutConnecting()
    {
        var (code, error) = await Run("drop", "mongodb://127.0.0.1:1");
        Assert.Equal(2, code);
        Assert.Contains("Unknown command 'drop'", error);
    }

    [Fact]
    public async Task InitWithoutHostsIsRefused()
    {
        var (code, error) = await Run("init", "mongodb://127.0.0.1:1");
        Assert.NotEqual(0, code);
        Assert.Contains("At least one replica-set host is required", error);
    }
}
