using System.Diagnostics;

// Runs the real tool against the replica set in OASIS_MONGO_REPLICA_SET_CONNECTION. Usage: <database>. Exit 2 when not configured.
if (args.Length != 1 || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OASIS_MONGO_REPLICA_SET_CONNECTION")))
{
    Console.Error.WriteLine("Pass the database name and set OASIS_MONGO_REPLICA_SET_CONNECTION to a disposable replica set (never Atlas).");
    return 2;
}
var start = new ProcessStartInfo("dotnet");
start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "NextGenSoftware.OASIS.HyperDrive.Migration.dll"));
start.ArgumentList.Add("--database");
start.ArgumentList.Add(args[0]);
using var process = Process.Start(start)!;
await process.WaitForExitAsync();
return process.ExitCode;
