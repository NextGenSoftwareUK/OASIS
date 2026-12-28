using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.UnitTests;

[TestClass]
public class AtomicHolonReplicationTests
{
    private const ProviderType Authority = ProviderType.RedisOASIS;
    private static readonly Guid Actor = Guid.NewGuid();

    private sealed class MemoryStore : IAtomicKeyValueBackend
    {
        private readonly Dictionary<string, (string Value, int Revision)> _values = new(StringComparer.Ordinal);
        private int _revision;
        public bool Lasting;

        private T Locked<T>(Func<T> action) { lock (_values) return action(); }
        public Task<string> GetAsync(string key, CancellationToken t = default) => Task.FromResult(Locked(() => _values.TryGetValue(key, out var v) ? v.Value : null))!;
        public Task PutAsync(string key, string value, CancellationToken t = default) { lock (_values) _values[key] = (value, ++_revision); return Task.CompletedTask; }
        public Task DeleteAsync(string key, CancellationToken t = default) { lock (_values) _values.Remove(key); return Task.CompletedTask; }
        public Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken t = default)
            => Task.FromResult(Locked<IReadOnlyList<string>>(() => _values.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToArray()));
        public Task VerifyAsync(CancellationToken t = default) => Task.CompletedTask;
        public async Task<KeyValueObservation?> ReadObservedAsync(string key, CancellationToken t = default)
        {
            await Task.Yield(); // Lets concurrent writers decide from the same observation.
            return Locked(() => _values.TryGetValue(key, out var v) ? new KeyValueObservation(v.Value, v.Revision.ToString()) : null);
        }
        public Task CreateOnlyAsync(string key, string value, CancellationToken t = default) => CommitAsync(new[] { KeyValueChange.Create(key, value) });
        public Task ReplaceUnchangedAsync(string key, string value, string revision, CancellationToken t = default) => CommitAsync(new[] { KeyValueChange.Replace(key, value, revision) });
        public Task DeleteUnchangedAsync(string key, string revision, CancellationToken t = default) => CommitAsync(new[] { KeyValueChange.Delete(key, revision) });
        public Task CommitAsync(IReadOnlyList<KeyValueChange> changes, CancellationToken t = default)
        {
            lock (_values)
            {
                foreach (var change in changes)
                {
                    var found = _values.TryGetValue(change.Key, out var held);
                    if (change.MustBeAbsent ? found : change.Revision != null && (!found || held.Revision.ToString() != change.Revision))
                        return Task.FromException(new NextGenSoftware.OASIS.API.Core.Helpers.StorageLifecycleConflictException("changed"));
                }
                foreach (var change in changes)
                    if (change.Deletes) _values.Remove(change.Key);
                    else if (change.Value != null) _values[change.Key] = (change.Value, ++_revision);
            }
            return Task.CompletedTask;
        }
        public Task<KeyValueDurability> ReadDurabilityAsync(CancellationToken t = default) => Task.FromResult(new KeyValueDurability(Lasting, "memory"));
    }

    private sealed class Provider : AtomicKeyValueStorageProviderBase
    {
        public Provider(bool lasting = false) : base(new MemoryStore { Lasting = lasting })
        {
            ProviderName = "AtomicTest";
            ProviderType = new EnumValue<ProviderType>(Authority);
        }
        protected override string StorageEndpoint => "memory";
    }

    private static ConditionalHolonWriteRequest Save(IHolon holon, Guid? expected) => new(
        new ConditionalHolonWrite(Guid.NewGuid(), Actor, Authority, new[] { new HolonWriteCondition(holon.Id, expected) }),
        ConditionalHolonOperation.Save, new[] { holon }, false);

    private static CommittedHolonReplicaRequest Delivery(IEnumerable<IHolon> committed)
        => new(Guid.NewGuid(), "source", Authority, Actor, ConditionalHolonOperation.Save, committed, false);

    private static async Task<IHolon> Write(Provider provider, IHolon holon, Guid? expected)
    {
        var result = await provider.ExecuteConditionalHolonWriteAsync(Save(holon, expected));
        Assert.IsFalse(result.IsError, result.Message);
        return result.Result.Single();
    }

    [TestMethod]
    public async Task AStaleRevisionIsRefused()
    {
        var provider = new Provider();
        var first = await Write(provider, new Holon { Id = Guid.NewGuid(), Name = "one" }, null);
        var revision = CosmicConcurrency.GetProviderRevisionId(first, Authority);
        first.Name = "two";
        await Write(provider, first, revision);
        var refused = await provider.ExecuteConditionalHolonWriteAsync(Save(first, revision));
        Assert.AreEqual(CosmicConcurrencyException.Code, refused.ErrorCode);
    }

    [TestMethod]
    public async Task AnOrdinarySaveMovesTheRevision()
    {
        var provider = new Provider();
        var first = await Write(provider, new Holon { Id = Guid.NewGuid(), Name = "one" }, null);
        var revision = CosmicConcurrency.GetProviderRevisionId(first, Authority);
        var saved = await provider.SaveHolonAsync(first, false);
        Assert.IsFalse(saved.IsError, saved.Message);
        Assert.AreNotEqual(revision, CosmicConcurrency.GetProviderRevisionId(saved.Result, Authority));
    }

    [TestMethod]
    public async Task ARepeatedOperationReturnsItsReceipt()
    {
        var provider = new Provider();
        var request = Save(new Holon { Id = Guid.NewGuid(), Name = "one" }, null);
        var first = await provider.ExecuteConditionalHolonWriteAsync(request);
        var again = await provider.ExecuteConditionalHolonWriteAsync(request);
        Assert.IsFalse(again.IsError, again.Message);
        Assert.AreEqual(first.Result.Single().VersionId, again.Result.Single().VersionId);
    }

    [TestMethod]
    public async Task AReceiverTakesTheNextVersionAndRefusesAGap()
    {
        var source = new Provider();
        var receiver = new Provider();
        var one = await Write(source, new Holon { Id = Guid.NewGuid(), Name = "one" }, null);
        var delivery = Delivery(new[] { one });
        var applied = await receiver.ApplyCommittedHolonReplicaAsync(delivery);
        Assert.IsFalse(applied.IsError, applied.Message);
        Assert.IsFalse((await receiver.ApplyCommittedHolonReplicaAsync(delivery)).IsError);
        Assert.IsFalse((await receiver.ApplyCommittedHolonReplicaAsync(Delivery(new[] { one }))).IsError, "already held");

        var two = await Write(source, one, CosmicConcurrency.GetProviderRevisionId(one, Authority));
        var three = await Write(source, two, CosmicConcurrency.GetProviderRevisionId(two, Authority));
        var gap = await receiver.ApplyCommittedHolonReplicaAsync(Delivery(new[] { three }));
        Assert.AreEqual("COSMIC_REPLICA_LINEAGE_CONFLICT", gap.ErrorCode);
    }

    [TestMethod]
    public async Task ABoundDeliveryLeavesAReceiptTheSenderCanRead()
    {
        var source = new Provider();
        var receiver = new Provider();
        var identity = (await receiver.CaptureStorageIdentityAsync()).Result;
        var other = (await source.CaptureStorageIdentityAsync()).Result;
        var one = await Write(source, new Holon { Id = Guid.NewGuid(), Name = "one" }, null);
        var delivery = Delivery(new[] { one });
        Assert.AreEqual("COSMIC_REPLICA_STORAGE_BINDING_MISMATCH",
            (await receiver.ApplyBoundCommittedHolonReplicaAsync(delivery, other)).ErrorCode);
        var read = new CommittedHolonReplicaReceiptReadRequest(delivery, identity);
        Assert.AreEqual(ConditionalHolonReceiptState.Absent, (await receiver.ReadCommittedHolonReplicaReceiptAsync(read)).Result.ReceiptState);
        var applied = await receiver.ApplyBoundCommittedHolonReplicaAsync(delivery, identity);
        Assert.IsFalse(applied.IsError, applied.Message);
        Assert.AreEqual(ConditionalHolonReceiptState.Committed, (await receiver.ReadCommittedHolonReplicaReceiptAsync(read)).Result.ReceiptState);
    }

    private static async Task<HolonReplicationEnrollment> Enrollment(Provider source, params string[] targets)
        => new("source", targets, (await source.CaptureStorageIdentityAsync()).Result);

    private static async Task<IHolon> Enrolled(Provider source, IHolon holon, Guid? expected, params string[] targets)
    {
        var result = await source.ExecuteReplicatingHolonWriteAsync(Save(holon, expected), await Enrollment(source, targets));
        Assert.IsFalse(result.IsError, result.Message);
        return result.Result.Single();
    }

    private static IHolonReplicationRouteInventoryOutbox Outbox(Provider source)
        => (IHolonReplicationRouteInventoryOutbox)source.GetHolonReplicationOutbox().Result;

    private static async Task<HolonDeliveryClaim> Claim(IHolonReplicationOutbox outbox, string target)
    {
        var claimed = await outbox.ClaimNextAsync(target, "worker", TimeSpan.FromMinutes(5));
        Assert.IsFalse(claimed.IsError, claimed.Message);
        return claimed.Result;
    }

    [TestMethod]
    public async Task AnEnrolledWriteQueuesOnceForEachTarget()
    {
        var source = new Provider(true);
        var request = Save(new Holon { Id = Guid.NewGuid(), Name = "one" }, null);
        var enrollment = await Enrollment(source, "a", "b");
        var first = await source.ExecuteReplicatingHolonWriteAsync(request, enrollment);
        Assert.IsFalse(first.IsError, first.Message);
        var again = await source.ExecuteReplicatingHolonWriteAsync(request, enrollment);
        Assert.IsFalse(again.IsError, again.Message);
        var other = await source.ExecuteReplicatingHolonWriteAsync(request, await Enrollment(source, "c"));
        Assert.AreEqual("COSMIC_OPERATION_ID_REUSED", other.ErrorCode);
        var heads = (await Outbox(source).ReadRouteHeadsAsync()).Result;
        CollectionAssert.AreEqual(new[] { "a", "b" }, heads.Heads.Select(head => head.TargetId).ToArray());
        CollectionAssert.AreEqual(new long[] { 1, 2 }, heads.Heads.Select(head => head.Sequence).ToArray());
    }

    [TestMethod]
    public async Task AClaimedDeliveryIsAppliedAndFinishedOnce()
    {
        var source = new Provider(true);
        var receiver = new Provider();
        var written = await Enrolled(source, new Holon { Id = Guid.NewGuid(), Name = "one" }, null, "a");
        var outbox = Outbox(source);
        var claim = await Claim(outbox, "a");
        Assert.IsNull(await Claim(outbox, "a"), "the lease is held");
        var applied = await receiver.ApplyCommittedHolonReplicaAsync(CommittedHolonReplicaPayload.ReadForTarget(claim.PayloadJson, "a"));
        Assert.IsFalse(applied.IsError, applied.Message);
        Assert.AreEqual(written.Id, applied.Result.Single().Id);
        Assert.IsTrue((await outbox.RenewAsync(claim, TimeSpan.FromMinutes(10))).Result);
        Assert.IsTrue((await outbox.FinishAsync(claim, HolonDeliveryOutcome.Completed)).Result);
        Assert.AreEqual("COSMIC_OUTBOX_LEASE_LOST", (await outbox.FinishAsync(claim, HolonDeliveryOutcome.Completed)).ErrorCode);
        Assert.AreEqual("COSMIC_OUTBOX_LEASE_LOST", (await outbox.RenewAsync(claim, TimeSpan.FromMinutes(1))).ErrorCode);
        Assert.AreEqual(HolonDeliveryState.Completed, (await outbox.InspectAsync(claim.Sequence)).Result.State);
        Assert.IsNull((await outbox.PeekNextAsync("a")).Result);
        Assert.IsNull(await Claim(outbox, "a"));
    }

    [TestMethod]
    public async Task AWaitingChangeHoldsLaterChangesToTheSameRecordOnly()
    {
        var source = new Provider(true);
        var one = await Enrolled(source, new Holon { Id = Guid.NewGuid(), Name = "one" }, null, "a");
        await Enrolled(source, one, CosmicConcurrency.GetProviderRevisionId(one, Authority), "a");
        await Enrolled(source, new Holon { Id = Guid.NewGuid(), Name = "other" }, null, "a");
        var outbox = Outbox(source);
        var first = await Claim(outbox, "a");
        var retry = await outbox.FinishAsync(first, HolonDeliveryOutcome.Retry, "UNREACHABLE", "later", DateTime.UtcNow.AddMinutes(30));
        Assert.IsTrue(retry.Result, retry.Message);
        Assert.AreEqual(3L, (await Claim(outbox, "a")).Sequence);
        Assert.IsNull(await Claim(outbox, "a"));
    }

    [TestMethod]
    public async Task AStoreThatCanForgetDoesNotEnroll()
    {
        var source = new Provider();
        var holon = new Holon { Id = Guid.NewGuid(), Name = "one" };
        var refused = await source.ExecuteReplicatingHolonWriteAsync(Save(holon, null), new HolonReplicationEnrollment("source", new[] { "a" }));
        Assert.AreEqual("COSMIC_REPLICATION_SOURCE_NOT_LASTING", refused.ErrorCode);
        await Write(source, holon, null); // Nothing was written by the refused request.
        Assert.IsNull((await Outbox(source).PeekNextAsync("a")).Result);
    }

    [TestMethod]
    public async Task AnotherStoresIdentityIsRefused()
    {
        var source = new Provider(true);
        var another = await Enrollment(new Provider(true), "a");
        await source.CaptureStorageIdentityAsync();
        var refused = await source.ExecuteReplicatingHolonWriteAsync(Save(new Holon { Id = Guid.NewGuid(), Name = "one" }, null), another);
        Assert.AreEqual("COSMIC_SOURCE_STORAGE_BINDING_MISMATCH", refused.ErrorCode);
        var outbox = source.GetBoundHolonReplicationOutbox(another.SourceStorageIdentity).Result;
        Assert.AreEqual("COSMIC_OUTBOX_SOURCE_STORAGE_BINDING_MISMATCH", (await outbox.PeekNextAsync("a")).ErrorCode);
    }

    [TestMethod]
    public async Task ConcurrentEnrolledWritesAreAllQueued()
    {
        var source = new Provider(true);
        var enrollment = await Enrollment(source, "a");
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() =>
            source.ExecuteReplicatingHolonWriteAsync(Save(new Holon { Id = Guid.NewGuid(), Name = "n" + i }, null), enrollment))));
        foreach (var result in results) Assert.IsFalse(result.IsError, result.Message);
        var outbox = Outbox(source);
        for (var i = 0; i < 8; i++) Assert.IsNotNull(await Claim(outbox, "a"));
        Assert.IsNull(await Claim(outbox, "a"));
    }
}
