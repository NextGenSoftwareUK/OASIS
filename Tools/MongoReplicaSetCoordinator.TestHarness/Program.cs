using System.Diagnostics;

// Runs the real MongoReplicaSetCoordinator against a real local replica set: init, then primary-port.
// Usage: set OASIS_COORDINATOR_TEST_MONGODB_URI (a local replica set, never Atlas) and pass the host:port of one member.
// Exit: 0 on success, 2 when the variable or host is missing, otherwise the tool's code. Signed: Tess (Claude).
var uri = Environment.GetEnvironmentVariable("OASIS_COORDINATOR_TEST_MONGODB_URI");
if (string.IsNullOrWhiteSpace(uri) || args.Length != 1) { Console.Error.WriteLine("Set OASIS_COORDINATOR_TEST_MONGODB_URI and pass one host:port."); return 2; }
if (uri.Contains("mongodb.net", StringComparison.OrdinalIgnoreCase)) { Console.Error.WriteLine("Never run against the shared Atlas cluster."); return 2; }

static int Run(params string[] toolArgs)
{
    var info = new ProcessStartInfo("dotnet") { UseShellExecute = false };
    info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "MongoReplicaSetCoordinator.dll"));
    foreach (var arg in toolArgs) info.ArgumentList.Add(arg);
    using var process = Process.Start(info)!;
    process.WaitForExit();
    return process.ExitCode;
}

var init = Run("init", uri, args[0]);
Console.WriteLine($"init exit {init}");
if (init != 0) return init;
var port = Run("primary-port", uri);
Console.WriteLine($"primary-port exit {port}");
return port;
