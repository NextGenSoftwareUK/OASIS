using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class HolonReplicaAccessTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Held = Guid.NewGuid();

    [Theory]
    [InlineData(true, 10, HolonReplicaOperation.Read, false, false, false)]
    [InlineData(true, 10, HolonReplicaOperation.Read, true, false, true)]
    [InlineData(true, 3600, HolonReplicaOperation.Read, true, false, true)]
    [InlineData(true, 10, HolonReplicaOperation.Save, false, false, false)]
    [InlineData(true, 10, HolonReplicaOperation.Delete, false, false, false)]
    [InlineData(true, 3600, HolonReplicaOperation.Save, true, false, true)]
    [InlineData(true, 3600, HolonReplicaOperation.Delete, true, false, true)]
    [InlineData(true, 10, HolonReplicaOperation.Avatar, true, false, false)]
    [InlineData(true, 10, HolonReplicaOperation.Read, true, true, false)]
    [InlineData(false, 10, HolonReplicaOperation.Read, true, false, false)]
    public void ReplicaAnswersOnlyWithinTheRule(bool enabled, int ageSeconds, HolonReplicaOperation operation,
        bool creator, bool heldRecord, bool expected)
    {
        var mark = new HolonReplicaCaughtUpMark(ProviderType.MongoDBOASIS, "source", "target",
            Now.AddSeconds(-ageSeconds), new HolonReplicationUnfinished(new[] { Held }, true));

        var allowed = HolonReplicaAccess.MayServe(enabled, mark, "source", "target",
            operation, heldRecord ? Held : Guid.NewGuid(), creator, out var refusal);

        Assert.Equal(expected, allowed);
        Assert.Equal(expected, refusal == null);
    }

    [Fact]
    public void UnmarkedIncompleteOrDifferentStoreIsRefusedEvenForTheCreator()
    {
        HolonReplicaCaughtUpMark Mark(string target, bool complete) => new(ProviderType.MongoDBOASIS, "source", target,
            Now, new HolonReplicationUnfinished(null, complete));
        foreach (var mark in new[] { null, Mark("target", false), Mark("replaced", true) })
            Assert.False(HolonReplicaAccess.MayServe(true, mark, "source", "target",
                HolonReplicaOperation.Read, Guid.NewGuid(), true, out _));
    }

    [Theory]
    [InlineData("unchanged", true)]
    [InlineData("public", false)]
    [InlineData("owner", false)]
    [InlineData("moved", false)]
    [InlineData("grant", false)]
    public void ASaveOnAReplicaMayNotWidenAccess(string change, bool allowed)
    {
        var owner = Guid.NewGuid();
        var stored = new Holon { CreatedByAvatarId = owner, ParentHolonId = Guid.NewGuid() };
        var proposed = new Holon { CreatedByAvatarId = owner, ParentHolonId = stored.ParentHolonId };
        if (change == "public") proposed.IsPublic = true;
        if (change == "owner") proposed.CreatedByAvatarId = Guid.NewGuid();
        if (change == "moved") proposed.ParentHolonId = Guid.NewGuid();
        if (change == "grant") proposed.MetaData[HolonPermissions.MetadataKey] = "{}";

        Assert.Equal(allowed, HolonReplicaAccess.WideningRefusal(stored, proposed) == null);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASaveOnAReplicaMayNotDropAStoredAccessEntry(bool kept)
    {
        var stored = new Holon();
        stored.MetaData[HolonPermissions.MetadataKey] = "{}";
        var proposed = new Holon();
        if (kept) proposed.MetaData[HolonPermissions.MetadataKey] = "{}";

        Assert.Equal(kept, HolonReplicaAccess.WideningRefusal(stored, proposed) == null);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("MongoDBOASIS, SQLLiteDBOASIS")]
    public void TheMainStoreComesFromConfigurationNotTheListInUse(string configured)
    {
        var manager = new ProviderManager(null, new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { StorageProviders = new StorageProviderSettings { AutoFailOverProviders = configured } } });
        if (configured == null)
            manager.SetAndReplaceAutoFailOverListForProviders(new List<EnumValue<ProviderType>>
                { new(ProviderType.MongoDBOASIS), new(ProviderType.SQLLiteDBOASIS) });

        manager.SetAndReplaceAutoFailOverListForProviders(new List<EnumValue<ProviderType>>
            { new(ProviderType.SQLLiteDBOASIS) });

        Assert.Equal(ProviderType.MongoDBOASIS, manager.NodeStorageProviderType);
    }

    [Fact]
    public void ARequestMayAddAReplicationStoreButNeverRemoveOne()
    {
        var manager = new ProviderManager(null, new OASISDNA());
        manager.IsAutoReplicationEnabled = true;
        manager.SetAndReplaceAutoReplicationListForProviders(new List<EnumValue<ProviderType>>
            { new(ProviderType.MongoDBOASIS), new(ProviderType.SQLLiteDBOASIS) });
        try
        {
            OASISRequestContext.RequestRoutingOverrides = new ProviderRoutingOverrides(
                autoReplicationEnabled: false, replicationProviders: new[] { ProviderType.MongoDBOASIS });

            var queued = manager.GetQueuedReplicationProviders();

            Assert.Contains(ProviderType.MongoDBOASIS, queued);
            Assert.Contains(ProviderType.SQLLiteDBOASIS, queued);
            Assert.Equal(ProviderType.MongoDBOASIS, manager.NodeStorageProviderType);
        }
        finally { OASISRequestContext.RequestRoutingOverrides = null; }
    }
}
