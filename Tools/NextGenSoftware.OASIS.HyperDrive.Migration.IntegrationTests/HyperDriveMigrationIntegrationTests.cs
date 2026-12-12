using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.HyperDrive.Migration.IntegrationTests;

/// <summary>Runs the real built tool as a process: with no replica set listening it must exit non-zero, never report success.</summary>
[TestClass]
public class HyperDriveMigrationIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task Backfill_against_a_closed_port_exits_with_an_error()
    {
        var start = new ProcessStartInfo("dotnet", "\"" + Path.Combine(AppContext.BaseDirectory, "NextGenSoftware.OASIS.HyperDrive.Migration.dll") + "\" --database oasis_migration_it")
        { RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment["OASIS_MONGO_REPLICA_SET_CONNECTION"] = "mongodb://127.0.0.1:1/?replicaSet=rs0&serverSelectionTimeoutMS=2000&connectTimeoutMS=1000";
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.AreEqual(1, process.ExitCode, await output + await error);
    }
}
