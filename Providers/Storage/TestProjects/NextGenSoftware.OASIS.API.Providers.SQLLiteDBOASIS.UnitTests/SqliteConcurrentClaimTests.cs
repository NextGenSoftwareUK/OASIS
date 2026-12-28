using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.UnitTests;

[TestClass]
public sealed class SqliteConcurrentClaimTests
{
    private const string Scope = "reward";

    /// <summary>Two callers creating different records under one key at the same moment: one commits, the other
    /// leaves nothing behind.</summary>
    [TestMethod]
    public Task TwoCallersRacingForOneClaimHaveExactlyOneWinner() => WithProvider(async provider =>
    {
        for (var round = 0; round < 25; round++)
        {
            var key = "claim " + round;
            var holons = new[] { NewHolon("first"), NewHolon("second") };
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var calls = holons.Select(holon => Task.Run(async () =>
            {
                await start.Task;
                return await Write(provider, holon, null, key);
            })).ToArray();
            start.SetResult();
            var results = await Task.WhenAll(calls);

            Assert.AreEqual(1, results.Count(result => !result.IsError),
                string.Join(" | ", results.Select(result => result.Message)));
            var winner = holons[results[0].IsError ? 1 : 0];
            var loser = holons[results[0].IsError ? 0 : 1];
            var holder = await provider.FindUniqueKeyHolderAsync(Scope, key);
            Assert.IsFalse(holder.IsError, holder.Message);
            Assert.AreEqual(winner.Id, holder.Result);
            Assert.IsNull((await provider.LoadHolonAsync(loser.Id, loadChildren: false)).Result);
        }
    });

    /// <summary>A write refused after it has begun is undone, and readers running at the same time never see it
    /// or fail because of it.</summary>
    [TestMethod]
    public Task ARolledBackWriteIsNeverSeenByReadersRunningBesideIt() => WithProvider(async provider =>
    {
        var held = await Write(provider, NewHolon("holder"), null, "taken");
        Assert.IsFalse(held.IsError, held.Message);
        var target = NewHolon("original");
        var created = await Write(provider, target, null, null);
        Assert.IsFalse(created.IsError, created.Message);

        using var stop = new CancellationTokenSource();
        var readers = Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
        {
            var reads = 0;
            while (!stop.IsCancellationRequested || reads == 0)
            {
                var loaded = await provider.LoadHolonAsync(target.Id, loadChildren: false);
                Assert.IsFalse(loaded.IsError, loaded.Message);
                Assert.AreEqual("original", loaded.Result.Name);
                reads++;
            }
        })).ToArray();

        try
        {
            for (var index = 0; index < 50; index++)
            {
                var current = (await provider.LoadHolonAsync(target.Id, loadChildren: false)).Result;
                var revision = CosmicConcurrency.GetProviderRevisionId(current, ProviderType.SQLLiteDBOASIS);
                current.Name = "changed " + index;
                var refused = await Write(provider, current, revision, "taken");
                Assert.IsTrue(refused.IsError, "A write claiming a held key must be refused.");
            }
        }
        finally { stop.Cancel(); }
        await Task.WhenAll(readers);
    });

    private static Holon NewHolon(string name) => new() { Id = Guid.NewGuid(), Name = name };

    private static Task<NextGenSoftware.OASIS.Common.OASISResult<IEnumerable<IHolon>>> Write(SQLLiteDBOASIS provider,
        IHolon holon, Guid? expectedRevision, string claim)
        => provider.ExecuteConditionalHolonUnitOfWorkAsync(new ConditionalHolonUnitOfWorkRequest(
            new ConditionalHolonWrite(Guid.NewGuid(), Guid.NewGuid(), ProviderType.SQLLiteDBOASIS,
                new[] { new HolonWriteCondition(holon.Id, expectedRevision) }),
            new[] { new ConditionalHolonUnitOfWorkEntry(holon, ConditionalHolonOperation.Save) },
            uniqueKeys: claim == null ? null : new[] { new CosmicUniqueKeyClaim(holon.Id, Scope, claim) }));

    private static async Task WithProvider(Func<SQLLiteDBOASIS, Task> test)
    {
        var path = Path.GetTempFileName();
        var cs = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ConnectionString;
        try
        {
            using var provider = new SQLLiteDBOASIS(cs);
            var activated = await provider.ActivateProviderAsync();
            Assert.IsFalse(activated.IsError, activated.Message);
            await test(provider);
        }
        finally
        {
            foreach (var file in new[] { path, path + "-wal", path + "-shm", path + "-journal" })
                File.Delete(file);
        }
    }
}
