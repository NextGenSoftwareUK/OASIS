using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.IntegrationTests;

public partial class SQLLiteDBOASISIntegrationTests
{
    [Fact]
    public async Task ApprovalIsRecordedOnceWithoutAnyWriteAndNeverReplaced()
    {
        using var store = new SQLLiteDBOASIS(TestConnectionString);
        (await store.ActivateProviderAsync()).IsError.Should().BeFalse();
        var source = (await store.CaptureStorageIdentityAsync()).Result;
        var target = new CosmicStorageIdentity(ProviderType.MongoDBOASIS, source.EndpointFingerprint, Guid.NewGuid());
        var route = new HolonReplicationRouteBinding(source, target, HolonReplicationRoutes.DefaultPolicyBinding);
        var approver = (IHolonReplicationDestinationApprover)store.GetBoundHolonReplicationOutbox(source).Result;
        HolonReplicationEnrollment Enrollment(HolonReplicationRouteBinding value)
            => new(value.SourceId, new[] { value.TargetId }, source, new[] { value });

        var first = await approver.ApproveDestinationsAsync(Enrollment(route));
        first.IsError.Should().BeFalse(first.Message);
        first.Result.Should().Be(1);
        (await approver.ApproveDestinationsAsync(Enrollment(route))).Result.Should().Be(0);
        BoundCount("CosmicHolonOutbox").Should().Be(0);

        var replaced = new HolonReplicationRouteBinding(source,
            new CosmicStorageIdentity(ProviderType.MongoDBOASIS, source.EndpointFingerprint, Guid.NewGuid()),
            HolonReplicationRoutes.DefaultPolicyBinding);
        (await approver.ApproveDestinationsAsync(Enrollment(replaced))).IsError.Should().BeTrue();
        (await approver.ReadDestinationBindingAsync(ProviderType.MongoDBOASIS)).Result.Route.TargetStorage.BindingFingerprint
            .Should().Be(target.BindingFingerprint);
    }

    [Fact]
    public async Task CaughtUpMarkIsKeptOnlyByItsTargetAndNeverMovesBackwards()
    {
        using var store = new SQLLiteDBOASIS(TestConnectionString);
        (await store.ActivateProviderAsync()).IsError.Should().BeFalse();
        var target = (await store.CaptureStorageIdentityAsync()).Result;
        var source = new CosmicStorageIdentity(ProviderType.MongoDBOASIS, target.EndpointFingerprint, Guid.NewGuid());
        var route = new HolonReplicationRouteBinding(source, target, HolonReplicationRoutes.DefaultPolicyBinding);

        var unmarked = await store.ReadCaughtUpMarkAsync(ProviderType.MongoDBOASIS);
        unmarked.IsError.Should().BeFalse(unmarked.Message);
        unmarked.Result.Should().BeNull();

        var at = DateTime.UtcNow;
        var held = Guid.NewGuid();
        var clean = new HolonReplicationUnfinished(null, true);
        var confirmed = await store.ConfirmCaughtUpAsync(route, at, new HolonReplicationUnfinished(new[] { held }, true));
        confirmed.IsError.Should().BeFalse(confirmed.Message);
        (await store.ConfirmCaughtUpAsync(route, at.AddMinutes(-5), clean)).IsError.Should().BeFalse();
        var mark = (await store.ReadCaughtUpMarkAsync(ProviderType.MongoDBOASIS)).Result;
        mark.ConfirmedAtUtc.Should().Be(at);
        mark.Unfinished.Records.Should().Equal(held);
        mark.SourceBinding.Should().Be(source.BindingFingerprint);
        mark.TargetBinding.Should().Be(target.BindingFingerprint);

        var elsewhere = new HolonReplicationRouteBinding(source,
            new CosmicStorageIdentity(ProviderType.SQLLiteDBOASIS, target.EndpointFingerprint, Guid.NewGuid()),
            HolonReplicationRoutes.DefaultPolicyBinding);
        (await store.ConfirmCaughtUpAsync(elsewhere, at.AddMinutes(1), clean)).IsError.Should().BeTrue();
        (await store.ReadCaughtUpMarkAsync(ProviderType.MongoDBOASIS)).Result.ConfirmedAtUtc.Should().Be(at);
    }
}
