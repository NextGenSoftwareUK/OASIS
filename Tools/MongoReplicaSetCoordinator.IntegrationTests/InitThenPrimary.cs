using System.Diagnostics;

namespace MongoReplicaSetCoordinator.IntegrationTests;

/// <summary>
/// Runs the real tool against a real mongod started with <c>--replSet oasisrs</c>. Set OASIS_REPLSET_TEST_HOST to its
/// host:port as the server sees itself. The run fails when it is missing; it never skips.
/// </summary>
public static class InitThenPrimary
{
    public sealed record Outcome(int InitExit, int SecondInitExit, string PrimaryPort, string ExpectedPort);

    public static async Task<Outcome> RunAsync()
    {
        var host = Environment.GetEnvironmentVariable("OASIS_REPLSET_TEST_HOST");
        if (string.IsNullOrWhiteSpace(host)) throw new InvalidOperationException("OASIS_REPLSET_TEST_HOST is required.");
        var connection = $"mongodb://{host}/?directConnection=true";
        var init = await ToolAsync("init", connection, host);
        var again = await ToolAsync("init", connection, host);
        var primary = await ToolAsync("primary-port", connection);
        if (primary.Exit != 0) throw new InvalidOperationException($"primary-port exited with {primary.Exit}.");
        return new Outcome(init.Exit, again.Exit, primary.Output, host.Split(':')[1]);
    }

    private static async Task<(int Exit, string Output)> ToolAsync(params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardOutput = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "MongoReplicaSetCoordinator.dll"));
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, output.Trim());
    }
}
