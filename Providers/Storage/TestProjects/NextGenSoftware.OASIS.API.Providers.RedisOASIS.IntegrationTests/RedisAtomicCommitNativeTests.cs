using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using StackExchange.Redis;

namespace NextGenSoftware.OASIS.API.Providers.RedisOASIS.IntegrationTests;

/// <summary>Against a real server: OASIS_ATOMIC_REDIS names it, OASIS_ATOMIC_REDIS_APPENDONLY says how it was started.</summary>
[TestClass, DoNotParallelize]
public class RedisAtomicCommitNativeTests
{
    private static string Setting(string name) => Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidOperationException(name + " must be set.");

    private static async Task<(ConnectionMultiplexer, IAtomicKeyValueBackend, string)> Open()
    {
        var mux = await ConnectionMultiplexer.ConnectAsync(Setting("OASIS_ATOMIC_REDIS"));
        var prefix = "oasis/atomic/" + Guid.NewGuid().ToString("N") + "/";
        var type = typeof(RedisOASIS).Assembly.GetType("NextGenSoftware.OASIS.API.Providers.RedisOASIS.RedisKeyValueBackend", true)!;
        Func<Task<IDatabase>> database = () => Task.FromResult(mux.GetDatabase());
        Func<Task<IReadOnlyList<IServer>>> primaries = () => Task.FromResult<IReadOnlyList<IServer>>(
            mux.GetEndPoints().Select(endpoint => mux.GetServer(endpoint)).ToArray());
        return (mux, (IAtomicKeyValueBackend)Activator.CreateInstance(type, database, primaries, prefix)!, prefix);
    }

    [TestMethod, TestCategory("AtomicCommit")]
    public async Task EveryChangeAppliesOrNoneDoes()
    {
        var (mux, backend, prefix) = await Open();
        using var owned = mux;
        string first = prefix + "first", second = prefix + "second", third = prefix + "third";

        await backend.CommitAsync(new[] { KeyValueChange.Create(first, "one"), KeyValueChange.Create(second, "two") });
        var held = (await backend.ReadObservedAsync(first))!;
        var stale = (await backend.ReadObservedAsync(second))!;
        await backend.PutAsync(second, "changed by another writer");

        // The last condition fails, so the earlier two changes must not show.
        await Assert.ThrowsExceptionAsync<StorageLifecycleConflictException>(() => backend.CommitAsync(new[]
        {
            KeyValueChange.Replace(first, "not written", held.Revision),
            KeyValueChange.Create(third, "not written"),
            KeyValueChange.Unchanged(second, stale.Revision)
        }));
        Assert.AreEqual("one", await backend.GetAsync(first));
        Assert.IsNull(await backend.GetAsync(third));

        await Assert.ThrowsExceptionAsync<StorageLifecycleConflictException>(() =>
            backend.CommitAsync(new[] { KeyValueChange.Put(third, "not written"), KeyValueChange.StillAbsent(first) }));
        Assert.IsNull(await backend.GetAsync(third));

        await backend.CommitAsync(new[] { KeyValueChange.Delete(first, held.Revision), KeyValueChange.Put(third, "three") });
        Assert.IsNull(await backend.GetAsync(first));
        Assert.AreEqual("three", await backend.GetAsync(third));
        await backend.DeleteAsync(second);
        await backend.DeleteAsync(third);
    }

    [TestMethod, TestCategory("AtomicCommit")]
    public async Task TheStoreSaysWhetherItIsLasting()
    {
        var (mux, backend, _) = await Open();
        using var owned = mux;
        var durability = await backend.ReadDurabilityAsync();
        Assert.AreEqual(Setting("OASIS_ATOMIC_REDIS_APPENDONLY") == "yes", durability.IsLasting, durability.Reason);
    }
}
