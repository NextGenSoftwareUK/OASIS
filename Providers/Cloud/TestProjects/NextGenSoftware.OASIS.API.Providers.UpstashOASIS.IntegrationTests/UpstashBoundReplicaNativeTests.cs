using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.UpstashOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class UpstashBoundReplicaNativeTests
{
    [TestMethod]
    public async Task ManagedUpstashBindsPrivateReplicaLineageAndReceipts()
    {
        var endpoint = Environment.GetEnvironmentVariable("OASIS_OWNED_UPSTASH_ENDPOINT")
            ?? throw new InvalidOperationException("The isolated managed Upstash fixture is required.");
        var token = Environment.GetEnvironmentVariable("OASIS_OWNED_UPSTASH_TOKEN")
            ?? throw new InvalidOperationException("The isolated managed Upstash writer is required.");
        using var provider = new UpstashOASIS(endpoint, token);
        provider.IsVersionControlEnabled = true;
        var activation = await provider.ActivateProviderAsync();
        Assert.IsFalse(activation.IsError, activation.Message);
        var captured = await provider.CaptureStorageIdentityAsync();
        Assert.IsFalse(captured.IsError, captured.Message);
        var binding = captured.Result;
        Assert.IsNotNull(binding);

        var actor = Guid.NewGuid();
        var id = Guid.NewGuid();
        var parent = Guid.NewGuid();
        var wrong = new CosmicStorageIdentity(binding.Authority, binding.EndpointFingerprint, Guid.NewGuid());
        CommittedHolonReplicaRequest Intent(ConditionalHolonOperation operation, Holon row)
        {
            CosmicConcurrency.SetProviderRevisionId(row, ProviderType.MongoDBOASIS, Guid.NewGuid());
            return new(Guid.NewGuid(), "owned-managed-fixture", ProviderType.MongoDBOASIS, actor,
                operation, new[] { row }, saveChildren: false);
        }

        var first = new Holon { Id = id, ParentHolonId = parent, CreatedByAvatarId = actor, IsPublic = false,
            IsActive = true, Name = "private replica first revision", Version = 1, VersionId = Guid.NewGuid() };
        var save = Intent(ConditionalHolonOperation.Save, first);
        var readReceipt = new CommittedHolonReplicaReceiptReadRequest(save, binding);
        var denied = await provider.ApplyBoundCommittedHolonReplicaAsync(save, wrong);
        Assert.AreEqual("COSMIC_REPLICA_STORAGE_BINDING_MISMATCH", denied.ErrorCode);
        var absent = await provider.ReadCommittedHolonReplicaReceiptAsync(readReceipt);
        Assert.IsFalse(absent.IsError, absent.Message);
        Assert.AreEqual(ConditionalHolonReceiptState.Absent, absent.Result.ReceiptState);

        var applied = await provider.ApplyBoundCommittedHolonReplicaAsync(save, binding);
        Assert.IsFalse(applied.IsError, applied.Message);
        var replay = await provider.ApplyBoundCommittedHolonReplicaAsync(save, binding);
        Assert.IsFalse(replay.IsError, replay.Message);
        var revision = CosmicConcurrency.GetProviderRevisionId(applied.Result.Single(), ProviderType.UpstashOASIS);
        Assert.IsNotNull(revision);
        Assert.AreEqual(revision, CosmicConcurrency.GetProviderRevisionId(replay.Result.Single(), ProviderType.UpstashOASIS));
        var loaded = await provider.LoadHolonAsync(id, loadChildren: false);
        Assert.IsFalse(loaded.IsError, loaded.ErrorCode + ": " + loaded.Message);
        var row = loaded.Result;
        Assert.IsNotNull(row);
        Assert.AreEqual(first.VersionId, row.VersionId);
        Assert.AreEqual(actor, row.CreatedByAvatarId);
        Assert.AreEqual(parent, row.ParentHolonId);
        Assert.IsFalse(row.IsPublic);
        var committed = await provider.ReadCommittedHolonReplicaReceiptAsync(readReceipt);
        Assert.IsFalse(committed.IsError, committed.Message);
        Assert.AreEqual(ConditionalHolonReceiptState.Committed, committed.Result.ReceiptState);

        var second = new Holon { Id = id, ParentHolonId = Guid.NewGuid(), CreatedByAvatarId = actor, IsPublic = false,
            IsActive = true, Name = "private replica second revision", Version = 2, VersionId = Guid.NewGuid(),
            PreviousVersionId = Guid.NewGuid() };
        var divergent = Intent(ConditionalHolonOperation.Save, second);
        var rejected = await provider.ApplyBoundCommittedHolonReplicaAsync(divergent, binding);
        Assert.AreEqual("COSMIC_REPLICA_LINEAGE_CONFLICT", rejected.ErrorCode);
        var noReceipt = await provider.ReadCommittedHolonReplicaReceiptAsync(
            new CommittedHolonReplicaReceiptReadRequest(divergent, binding));
        Assert.IsFalse(noReceipt.IsError, noReceipt.Message);
        Assert.AreEqual(ConditionalHolonReceiptState.Absent, noReceipt.Result.ReceiptState);

        second.PreviousVersionId = first.VersionId;
        var advanced = await provider.ApplyBoundCommittedHolonReplicaAsync(Intent(ConditionalHolonOperation.Save, second), binding);
        Assert.IsFalse(advanced.IsError, advanced.Message);
        Assert.AreEqual(second.VersionId, (await provider.LoadHolonAsync(id, loadChildren: false)).Result?.VersionId);
        Assert.AreEqual(first.VersionId, (await provider.LoadHolonAsync(id, loadChildren: false, version: 1)).Result?.VersionId);

        var tombstone = new Holon { Id = id, CreatedByAvatarId = actor, IsPublic = false, IsActive = false,
            Name = second.Name, Version = 3, VersionId = Guid.NewGuid(), PreviousVersionId = second.VersionId,
            DeletedByAvatarId = actor, DeletedDate = DateTime.UtcNow };
        var deletion = Intent(ConditionalHolonOperation.HardDelete, tombstone);
        var deleted = await provider.ApplyBoundCommittedHolonReplicaAsync(deletion, binding);
        Assert.IsTrue(!deleted.IsError && deleted.IsDeleted, deleted.Message);
        Assert.IsNull((await provider.LoadHolonAsync(id, loadChildren: false)).Result);
        var deletionReceipt = await provider.ReadCommittedHolonReplicaReceiptAsync(
            new CommittedHolonReplicaReceiptReadRequest(deletion, binding));
        Assert.IsFalse(deletionReceipt.IsError, deletionReceipt.Message);
        Assert.AreEqual(ConditionalHolonReceiptState.Committed, deletionReceipt.Result.ReceiptState);
    }
}
