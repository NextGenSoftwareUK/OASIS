using System.Diagnostics;
using MongoDB.Driver;

namespace MongoReplicaSetCoordinator.TestHarness;

/// <summary>
/// The real tool against a disposable local mongod started with --replSet oasisrs. MONGO_REPLICA_TEST_URI is its direct
/// connection string, MONGO_REPLICA_TEST_HOST the host:port the replica set should advertise.
/// </summary>
public static class CoordinatorRun
{
    private static string Required(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value : throw new InvalidOperationException(name + " is required (a disposable local mongod --replSet oasisrs).");

    public static async Task RunAsync()
    {
        string connection = Required("MONGO_REPLICA_TEST_URI"), host = Required("MONGO_REPLICA_TEST_HOST");
        foreach (var server in new MongoUrl(connection).Servers)
            Require(server.Host is "localhost" or "127.0.0.1" or "::1", "only a MongoDB on this machine may be used");

        var init = await ToolAsync("init", connection, host);
        Require(init.Code == 0, "init: " + init.Error);
        var again = await ToolAsync("init", connection, host);
        Require(again.Code == 0, "init must succeed on an initialised set: " + again.Error);
        var port = await ToolAsync("primary-port", connection);
        Require(port.Code == 0 && port.Output.Trim() == new Uri("mongodb://" + host).Port.ToString(),
            $"primary-port printed '{port.Output.Trim()}': {port.Error}");
    }

    public static async Task<(int Code, string Output, string Error)> ToolAsync(params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "MongoReplicaSetCoordinator.dll"));
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        string error = await process.StandardError.ReadToEndAsync();
        string text = await output;
        await process.WaitForExitAsync();
        return (process.ExitCode, text, error);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
