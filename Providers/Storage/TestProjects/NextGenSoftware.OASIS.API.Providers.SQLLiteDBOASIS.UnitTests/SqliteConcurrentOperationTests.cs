using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.UnitTests;

[TestClass]
public sealed class SqliteConcurrentOperationTests
{
    /// <summary>One provider instance serves requests and background workers at once, so no two operations may
    /// share a database context.</summary>
    [TestMethod]
    public async Task OneProviderServesConcurrentReadsSavesAndRefillReads()
    {
        var path = Path.GetTempFileName();
        var cs = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ConnectionString;
        try
        {
            using var provider = new SQLLiteDBOASIS(cs);
            var activated = await provider.ActivateProviderAsync();
            Assert.IsFalse(activated.IsError, activated.Message);

            var seeded = Enumerable.Range(0, 20).Select(index => new Holon { Id = Guid.NewGuid(), Name = "seed " + index }).ToList();
            foreach (var holon in seeded)
            {
                var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
                Assert.IsFalse(saved.IsError, saved.Message);
            }

            // Task.Run and a shared start gate: SQLite's async calls complete synchronously, so without
            // separate threads the operations would run one after another.
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Task Worker(Func<int, Task> operation) => Task.Run(async () =>
            {
                await start.Task;
                for (var index = 0; index < 100; index++) await operation(index);
            });

            async Task Read(int index)
            {
                var expected = seeded[index % seeded.Count];
                var loaded = await provider.LoadHolonAsync(expected.Id, loadChildren: false);
                Assert.IsFalse(loaded.IsError, loaded.Message);
                Assert.AreEqual(expected.Name, loaded.Result.Name);
            }

            var added = new System.Collections.Concurrent.ConcurrentBag<Guid>();
            async Task Save(int index)
            {
                var holon = new Holon { Id = Guid.NewGuid(), Name = "added " + index };
                var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
                Assert.IsFalse(saved.IsError, saved.Message);
                added.Add(holon.Id);
            }

            async Task RefillRead(int index)
            {
                using var session = ((IHolonReplicaRefillTarget)provider).OpenRefillSession();
                var loaded = await session.LoadHolonAsync(seeded[index % seeded.Count].Id);
                Assert.IsFalse(loaded.IsError, loaded.Message);
            }

            var workers = new[] { Worker(Read), Worker(Read), Worker(Read), Worker(Read), Worker(Save), Worker(Save), Worker(RefillRead) };
            start.SetResult();
            await Task.WhenAll(workers);

            Assert.AreEqual(200, added.Count);
            foreach (var id in added)
            {
                var loaded = await provider.LoadHolonAsync(id, loadChildren: false);
                Assert.IsFalse(loaded.IsError, loaded.Message);
                Assert.IsNotNull(loaded.Result);
            }
        }
        finally
        {
            foreach (var file in new[] { path, path + "-wal", path + "-shm", path + "-journal" })
                File.Delete(file);
        }
    }
}
