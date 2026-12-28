using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.UnitTests;

/// <summary>Prints what one request at a time costs, so the same file run on two revisions compares them.</summary>
[TestClass]
public sealed class SqliteSingleRequestSpeedTests
{
    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task ReportSingleRequestLoadAndSaveTimes()
    {
        var path = Path.GetTempFileName();
        var cs = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ConnectionString;
        try
        {
            using var provider = new SQLLiteDBOASIS(cs);
            var activated = await provider.ActivateProviderAsync();
            Assert.IsFalse(activated.IsError, activated.Message);
            var seeded = new Holon { Id = Guid.NewGuid(), Name = "speed" };
            Assert.IsFalse((await provider.SaveHolonAsync(seeded, saveChildren: false)).IsError);

            async Task<double> Median(int count, Func<Task> operation)
            {
                var times = new double[count];
                for (var index = 0; index < count; index++)
                {
                    var watch = Stopwatch.StartNew();
                    await operation();
                    times[index] = watch.Elapsed.TotalMilliseconds;
                }
                Array.Sort(times);
                return times[count / 2];
            }

            var load = await Median(500, async () =>
                Assert.IsFalse((await provider.LoadHolonAsync(seeded.Id, loadChildren: false)).IsError));
            var save = await Median(200, async () => Assert.IsFalse(
                (await provider.SaveHolonAsync(new Holon { Id = Guid.NewGuid(), Name = "speed" }, saveChildren: false)).IsError));
            var line = $"SQLITE_SPEED|medianLoadMs={load:F3}|medianSaveMs={save:F3}";
            TestContext.WriteLine(line);
            Console.WriteLine(line);
        }
        finally
        {
            foreach (var file in new[] { path, path + "-wal", path + "-shm", path + "-journal" })
                File.Delete(file);
        }
    }
}
