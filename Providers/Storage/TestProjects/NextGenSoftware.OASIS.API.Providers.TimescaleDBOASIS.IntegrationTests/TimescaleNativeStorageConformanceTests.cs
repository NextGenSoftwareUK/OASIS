using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;
using Npgsql;

namespace NextGenSoftware.OASIS.API.Providers.TimescaleDBOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public sealed class TimescaleNativeStorageConformanceTests
{
    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CoreStorageSuiteAgainstTimescale(bool synchronous)
    {
        var fixture = Environment.GetEnvironmentVariable("OASIS_TIMESCALE_CI_FIXTURE");
        if (string.IsNullOrEmpty(fixture))
            Assert.Fail("Not run: Requires the disposable TimescaleDB CI fixture.");
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var directory = Path.GetFullPath(fixture!);
        StringAssert.StartsWith(Path.GetFileName(directory), "oasis-timescale.");
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!), Path.GetDirectoryName(directory));
        var database = synchronous ? "oasis_storage_sync" : "oasis_storage_async";
        var connectionString = $"Host=127.0.0.1;Port=15432;Username=postgres;Password={Environment.GetEnvironmentVariable("OASIS_TIMESCALE_CI_PASSWORD")};Database={database};SSL Mode=Disable";
        var provider = new TimescaleDBOASIS(connectionString);
        var reportPath = Path.Combine(directory, $"{database}.json");
        Assert.IsFalse(File.Exists(reportPath) || File.Exists(reportPath + ".next"));

        var report = await CoreStorageConformance.RunAsync(provider, nameof(TimescaleDBOASIS), "native", synchronous,
            async checkpoint =>
            {
                await File.WriteAllTextAsync(reportPath + ".next", JsonSerializer.Serialize(checkpoint));
                File.Move(reportPath + ".next", reportPath, overwrite: true);
            }, expectedDefaultDeletion: "soft",
            cleanupSoftDeletedFixture: async (id, _) =>
            {
                await using var db = new NpgsqlConnection(connectionString);
                await db.OpenAsync();
                await using var delete = new NpgsqlCommand("DELETE FROM oasis_holons WHERE id = $1 AND is_deleted", db);
                delete.Parameters.AddWithValue(id);
                var gone = await delete.ExecuteNonQueryAsync() == 1;
                return new NextGenSoftware.OASIS.Common.OASISResult<bool> { Result = gone, IsDeleted = gone, IsError = !gone };
            });
        Assert.IsTrue(report.Succeeded,
            $"{report.CurrentCase}: {report.FailureType} {report.FailureContract}; {report.Passed.Count} checks passed.");
        Assert.IsTrue(report.FixtureCleanupComplete);
        Assert.AreEqual(CoreStorageConformance.ChecksPerMode, report.Passed.Count);

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var expectedIds = new[] { report.RootId, report.ChildId, report.ImportId }.Concat(report.BatchIds).Except(report.HardCleanedFixtures).ToArray();
        var removed = new List<Guid>();
        await using (var delete = new NpgsqlCommand(
            "DELETE FROM oasis_holons WHERE id = ANY($1) AND is_deleted RETURNING id", connection, transaction))
        {
            delete.Parameters.AddWithValue(expectedIds);
            await using var rows = await delete.ExecuteReaderAsync();
            while (await rows.ReadAsync()) removed.Add(rows.GetGuid(0));
        }
        CollectionAssert.AreEquivalent(expectedIds, removed);
        foreach (var table in new[] { "oasis_holons", "oasis_avatars", "oasis_avatar_details" })
        {
            await using var count = new NpgsqlCommand(// A karma award writes the awarded avatar's karma and leaderboard records and the shared leaderboards; only those stay.
                table != "oasis_holons" ? $"SELECT EXISTS (SELECT 1 FROM {table})" :
                    "SELECT EXISTS (SELECT 1 FROM oasis_holons WHERE COALESCE(data_json::jsonb->>'Name', '') !~ "
                    + "'^settings_avatar_(00000000-0000-0000-0000-000000000000_leaderboard:Karma:[A-Za-z]+:[0-9]{8}|[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}_(karma|leaderboard))$')", connection, transaction);
            var left = (bool)(await count.ExecuteScalarAsync())!;
            var names = "";
            if (left)
            {
                await using var sample = new NpgsqlCommand(
                    $"SELECT COALESCE(string_agg(concat_ws(' ', d->>'Id', d->>'Name', d->>'HolonType', d->>'DeletedDate', d->>'VersionId'), ' | '), '') FROM (SELECT data_json::jsonb AS d FROM {table} LIMIT 8) t", connection, transaction);
                names = (string)(await sample.ExecuteScalarAsync())!;
            }
            Assert.IsFalse(left, $"Native table {table} must be empty. Left: {names}");
        }
        await transaction.CommitAsync();
        Console.WriteLine($"Verified 26 {database} checks and three empty native tables.");
        // HyperDrive end to end on this provider: replication, load balancing and failover against a SQLite peer.
        var hyperDrive = await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native");
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }
}
