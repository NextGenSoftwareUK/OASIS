using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public partial class CosmicTrackingTests
{
    private static void ReplicateToMongo(ProviderManager providers)
    {
        var target = new Mock<IOASISStorageProvider>();
        target.SetupAllProperties();
        target.As<IBoundCommittedHolonReplicaStorageProvider>();
        target.As<ICosmicStorageIdentityProvider>().Setup(value => value.CaptureStorageIdentityAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OASISResult<CosmicStorageIdentity>(ControlledNativeIdentity(ProviderType.MongoDBOASIS)));
        target.SetupGet(value => value.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.MongoDBOASIS));
        target.SetupGet(value => value.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
        target.Object.IsProviderActivated = true;
        providers.RegisterProvider(target.Object);
        providers.PublishRoutingOverrides(new ProviderRoutingOverrides(autoReplicationEnabled: true,
            replicationProviders: new[] { ProviderType.MongoDBOASIS })).IsError.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PlainSaveOfAReplicatedStoreQueuesDeliveryWithTheWrite(bool batch)
    {
        await Task.Run(async () =>
        {
            var fixture = Fixture(true, conditional: true, atomicReplication: true, boundReplication: true);
            ReplicateToMongo(fixture.Providers);
            fixture.Provider.As<IAtomicHolonReplicationStorageProvider>()
                .Setup(value => value.ExecuteReplicatingHolonWriteAsync(It.IsAny<ConditionalHolonWriteRequest>(),
                    It.IsAny<HolonReplicationEnrollment>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((ConditionalHolonWriteRequest request, HolonReplicationEnrollment _, CancellationToken __) =>
                    new OASISResult<IEnumerable<IHolon>>(request.Roots) { IsSaved = true });
            var holon = new Holon { Name = "plain" };

            var error = batch
                ? (await fixture.Manager.SaveHolonsAsync(new IHolon[] { holon }, Guid.NewGuid())).IsError
                : (await fixture.Manager.SaveHolonAsync(holon, Guid.NewGuid())).IsError;

            error.Should().BeFalse();
            holon.Id.Should().NotBeEmpty();
            fixture.Provider.Invocations.Count(call => call.Method.Name == "ExecuteReplicatingHolonWriteAsync").Should().Be(1);
            fixture.Provider.Invocations.Should().NotContain(call => call.Method.Name.StartsWith("SaveHolon"));
        });
    }

    [Fact]
    public async Task PlainSaveOfAStaleCopyExpectsTheStoredRevision()
    {
        await Task.Run(async () =>
        {
            var fixture = Fixture(true, conditional: true, atomicReplication: true, boundReplication: true);
            ReplicateToMongo(fixture.Providers);
            var id = Guid.NewGuid();
            var newest = Guid.NewGuid();
            var stored = new Holon { Id = id, Name = "newest" };
            CosmicConcurrency.SetProviderRevisionId(stored, ProviderType.SQLLiteDBOASIS, newest);
            fixture.Provider.Setup(value => value.LoadHolonAsync(id, false, true, 0, true, false, 0))
                .ReturnsAsync(new OASISResult<IHolon>(stored) { IsLoaded = true });
            ConditionalHolonWriteRequest? submitted = null;
            fixture.Provider.As<IAtomicHolonReplicationStorageProvider>()
                .Setup(value => value.ExecuteReplicatingHolonWriteAsync(It.IsAny<ConditionalHolonWriteRequest>(),
                    It.IsAny<HolonReplicationEnrollment>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((ConditionalHolonWriteRequest request, HolonReplicationEnrollment _, CancellationToken __) =>
                {
                    submitted = request;
                    return new OASISResult<IEnumerable<IHolon>>(request.Roots) { IsSaved = true };
                });
            var stale = new Holon { Id = id, Name = "edited" };
            CosmicConcurrency.SetProviderRevisionId(stale, ProviderType.SQLLiteDBOASIS, Guid.NewGuid());

            var result = await fixture.Manager.SaveHolonAsync(stale, Guid.NewGuid());

            result.IsError.Should().BeFalse(result.Message);
            submitted!.Write.Conditions.Single().ExpectedRevisionId.Should().Be(newest);
        });
    }

    [Fact]
    public async Task PlainSaveIsNotRefusedWhenACopyCannotBeQueued()
    {
        await Task.Run(async () =>
        {
            var fixture = Fixture(true, conditional: true, atomicReplication: true, boundReplication: true);
            // No committed-replica receiver, so planning the copy's delivery fails.
            var target = new Mock<IOASISStorageProvider>();
            target.SetupAllProperties();
            target.SetupGet(value => value.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.MongoDBOASIS));
            target.SetupGet(value => value.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
            target.Object.IsProviderActivated = true;
            fixture.Providers.RegisterProvider(target.Object);
            fixture.Providers.PublishRoutingOverrides(new ProviderRoutingOverrides(autoReplicationEnabled: true,
                replicationProviders: new[] { ProviderType.MongoDBOASIS })).IsError.Should().BeFalse();

            var result = await fixture.Manager.SaveHolonAsync(new Holon { Name = "unqueued" }, Guid.NewGuid());

            result.IsError.Should().BeFalse(result.Message);
            fixture.Provider.Invocations.Should().Contain(call => call.Method.Name.StartsWith("SaveHolon"));
            fixture.Provider.Invocations.Should().NotContain(call => call.Method.Name.Contains("Replicating"));
        });
    }

    [Fact]
    public async Task PlainSaveWithoutAnotherReplicationTargetKeepsTheDirectSave()
    {
        var fixture = Fixture(true, conditional: true, atomicReplication: true, boundReplication: true);

        var result = await fixture.Manager.SaveHolonAsync(new Holon { Name = "direct" }, Guid.NewGuid());

        result.IsError.Should().BeFalse(result.Message);
        fixture.Provider.Invocations.Should().NotContain(call => call.Method.Name.Contains("Replicating"));
    }
}
