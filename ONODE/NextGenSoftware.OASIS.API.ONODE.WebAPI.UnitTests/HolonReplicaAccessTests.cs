using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class HolonReplicaAccessTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Held = Guid.NewGuid();

    [Theory]
    [InlineData(true, 10, HolonReplicaOperation.Read, false, false, true)]
    [InlineData(true, 59, HolonReplicaOperation.Read, false, false, true)]
    [InlineData(true, 60, HolonReplicaOperation.Read, false, false, false)]
    [InlineData(true, 3600, HolonReplicaOperation.Read, true, false, true)]
    [InlineData(true, 10, HolonReplicaOperation.Save, false, false, false)]
    [InlineData(true, 10, HolonReplicaOperation.Delete, false, false, false)]
    [InlineData(true, 3600, HolonReplicaOperation.Save, true, false, true)]
    [InlineData(true, 10, HolonReplicaOperation.Avatar, true, false, false)]
    [InlineData(true, 10, HolonReplicaOperation.Read, true, true, false)]
    [InlineData(true, -1, HolonReplicaOperation.Read, true, false, false)]
    [InlineData(false, 10, HolonReplicaOperation.Read, true, false, false)]
    public void ReplicaAnswersOnlyWithinTheRule(bool enabled, int ageSeconds, HolonReplicaOperation operation,
        bool creator, bool heldRecord, bool expected)
    {
        var mark = new HolonReplicaCaughtUpMark(ProviderType.MongoDBOASIS, "source", "target",
            Now.AddSeconds(-ageSeconds), new HolonReplicationUnfinished(new[] { Held }, true));

        var allowed = HolonReplicaAccess.MayServe(enabled, mark, "source", "target", Now, TimeSpan.FromSeconds(60),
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
            Assert.False(HolonReplicaAccess.MayServe(true, mark, "source", "target", Now, TimeSpan.FromSeconds(60),
                HolonReplicaOperation.Read, Guid.NewGuid(), true, out _));
    }
}
