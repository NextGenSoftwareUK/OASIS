using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.Providers.RedisOASIS.IntegrationTests;

/// <summary>Conditional writes and replica receipt against a real server named by OASIS_ATOMIC_REDIS.</summary>
[TestClass, DoNotParallelize]
public class RedisReplicaReceiveNativeTests
{
    private static readonly Guid Actor = Guid.NewGuid();

    // One key for every instance: listing reads each record in the shared private namespace, so all must decrypt.
    private static readonly byte[] SharedKey = RandomNumberGenerator.GetBytes(32);

    private static RedisOASIS Open()
    {
        var server = Environment.GetEnvironmentVariable("OASIS_ATOMIC_REDIS")
            ?? throw new InvalidOperationException("OASIS_ATOMIC_REDIS must be set.");
        var key = SharedKey;
        return new RedisOASIS(server, () => (byte[])key.Clone(), "oasis/replica/" + Guid.NewGuid().ToString("N") + "/")
        { IsVersionControlEnabled = true };
    }

    private static ConditionalHolonWriteRequest Write(IHolon holon, ConditionalHolonOperation operation, Guid? expected) => new(
        new ConditionalHolonWrite(Guid.NewGuid(), Actor, ProviderType.RedisOASIS, new[] { new HolonWriteCondition(holon.Id, expected) }),
        operation, new[] { holon }, false);

    private static Guid? Revision(IHolon holon) => CosmicConcurrency.GetProviderRevisionId(holon, ProviderType.RedisOASIS);

    [TestMethod, TestCategory("AtomicCommit")]
    public async Task ConditionalWritesCompareTheRevisionAndKeepTheirReceipt()
    {
        using var store = Open();
        var request = Write(new Holon { Id = Guid.NewGuid(), Name = "one" }, ConditionalHolonOperation.Save, null);
        var created = await store.ExecuteConditionalHolonWriteAsync(request);
        Assert.IsFalse(created.IsError, created.Message);
        var one = created.Result.Single();
        var replayed = await store.ExecuteConditionalHolonWriteAsync(request);
        Assert.AreEqual(one.VersionId, replayed.Result.Single().VersionId);

        var stale = Revision(one);
        one.Name = "two";
        var updated = await store.ExecuteConditionalHolonWriteAsync(Write(one, ConditionalHolonOperation.Save, stale));
        Assert.IsFalse(updated.IsError, updated.Message);
        var refused = await store.ExecuteConditionalHolonWriteAsync(Write(one, ConditionalHolonOperation.Save, stale));
        Assert.AreEqual(CosmicConcurrencyException.Code, refused.ErrorCode);
        var removed = await store.ExecuteConditionalHolonWriteAsync(
            Write(updated.Result.Single(), ConditionalHolonOperation.HardDelete, Revision(updated.Result.Single())));
        Assert.IsFalse(removed.IsError, removed.Message);
        Assert.IsTrue((await store.LoadHolonAsync(one.Id)).IsError);
    }

    [TestMethod, TestCategory("AtomicCommit")]
    public async Task ADeliveredChangeIsAppliedOnceWithAReceipt()
    {
        using var source = Open();
        using var receiver = Open();
        var written = await source.ExecuteConditionalHolonWriteAsync(
            Write(new Holon { Id = Guid.NewGuid(), Name = "one" }, ConditionalHolonOperation.Save, null));
        Assert.IsFalse(written.IsError, written.Message);
        var delivery = new CommittedHolonReplicaRequest(Guid.NewGuid(), "source", ProviderType.RedisOASIS, Actor,
            ConditionalHolonOperation.Save, written.Result, false);
        var identity = (await receiver.CaptureStorageIdentityAsync()).Result;
        var read = new CommittedHolonReplicaReceiptReadRequest(delivery, identity);
        Assert.AreEqual(ConditionalHolonReceiptState.Absent, (await receiver.ReadCommittedHolonReplicaReceiptAsync(read)).Result.ReceiptState);

        var applied = await receiver.ApplyBoundCommittedHolonReplicaAsync(delivery, identity);
        Assert.IsFalse(applied.IsError, applied.Message);
        var again = await receiver.ApplyBoundCommittedHolonReplicaAsync(delivery, identity);
        Assert.AreEqual(Revision(applied.Result.Single()), Revision(again.Result.Single()));
        Assert.AreEqual(ConditionalHolonReceiptState.Committed, (await receiver.ReadCommittedHolonReplicaReceiptAsync(read)).Result.ReceiptState);
        var loaded = await receiver.LoadHolonAsync(written.Result.Single().Id);
        Assert.IsFalse(loaded.IsError, loaded.Message);
        Assert.IsNotNull(loaded.Result, loaded.Message);
        Assert.AreEqual("one", loaded.Result.Name);
    }
}
