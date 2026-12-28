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
        public Task<string> GetAsync(string key, CancellationToken t = default) => Task.FromResult(_values.TryGetValue(key, out var v) ? v.Value : null)!;
        public Task PutAsync(string key, string value, CancellationToken t = default) { _values[key] = (value, ++_revision); return Task.CompletedTask; }
        public Task DeleteAsync(string key, CancellationToken t = default) { _values.Remove(key); return Task.CompletedTask; }
        public Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken t = default)
            => Task.FromResult<IReadOnlyList<string>>(_values.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToArray());
        public Task VerifyAsync(CancellationToken t = default) => Task.CompletedTask;
        public Task<KeyValueObservation?> ReadObservedAsync(string key, CancellationToken t = default)
            => Task.FromResult(_values.TryGetValue(key, out var v) ? new KeyValueObservation(v.Value, v.Revision.ToString()) : null);
        public Task CreateOnlyAsync(string key, string value, CancellationToken t = default) => CommitAsync(new[] { KeyValueChange.Create(key, value) });
        public Task ReplaceUnchangedAsync(string key, string value, string revision, CancellationToken t = default) => CommitAsync(new[] { KeyValueChange.Replace(key, value, revision) });
        public Task DeleteUnchangedAsync(string key, string revision, CancellationToken t = default) => CommitAsync(new[] { KeyValueChange.Delete(key, revision) });
        public Task CommitAsync(IReadOnlyList<KeyValueChange> changes, CancellationToken t = default)
        {
            foreach (var change in changes)
            {
                var found = _values.TryGetValue(change.Key, out var held);
                if (change.MustBeAbsent ? found : change.Revision != null && (!found || held.Revision.ToString() != change.Revision))
                    throw new NextGenSoftware.OASIS.API.Core.Helpers.StorageLifecycleConflictException("changed");
            }
            foreach (var change in changes)
                if (change.Deletes) _values.Remove(change.Key);
                else if (change.Value != null) _values[change.Key] = (change.Value, ++_revision);
            return Task.CompletedTask;
        }
        public Task<KeyValueDurability> ReadDurabilityAsync(CancellationToken t = default) => Task.FromResult(new KeyValueDurability(false, "memory"));
    }

    private sealed class Provider : AtomicKeyValueStorageProviderBase
    {
        public Provider() : base(new MemoryStore())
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
}
