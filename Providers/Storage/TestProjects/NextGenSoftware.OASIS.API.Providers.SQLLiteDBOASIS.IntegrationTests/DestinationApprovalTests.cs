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
}
