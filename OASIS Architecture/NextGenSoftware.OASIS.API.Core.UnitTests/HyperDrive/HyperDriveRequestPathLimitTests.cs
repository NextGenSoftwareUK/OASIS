using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

/// <summary>Time limits and bounded telemetry on the request path (deep audit 2026-12-23, findings 9, 14 and 60).</summary>
public sealed partial class HyperDriveProviderExecutionTests
{
    private static (ProviderManager Manager, Mock<IOASISStorageProvider> Primary, Mock<IOASISStorageProvider> Secondary)
        CreateTimeLimitedPair(bool replicate = false)
    {
        var dna = CreateDna(HyperDriveModes.V2);
        dna.OASIS.SubscriptionConfig.PlanType = "Gold";
        dna.OASIS.StorageProviders.ProviderMethodCallTimeOutSeconds = 1;
        var manager = new ProviderManager(null, dna) { IsAutoFailOverEnabled = true, IsAutoReplicationEnabled = replicate, IsAutoLoadBalanceEnabled = false };
        var primary = CreateActiveProvider();
        var secondary = CreateActiveProvider(ProviderType.LocalFileOASIS, "time-limit-secondary");
        manager.RegisterProvider(primary.Object);
        manager.RegisterProvider(secondary.Object);
        manager.SetAndReplaceAutoFailOverListForProviders(new[] {
            new EnumValue<ProviderType>(ProviderType.MongoDBOASIS), new EnumValue<ProviderType>(ProviderType.LocalFileOASIS) })
            .IsError.Should().BeFalse();
        manager.SetAndReplaceAutoReplicationListForProviders(new[] { new EnumValue<ProviderType>(ProviderType.MongoDBOASIS) })
            .IsError.Should().BeFalse();
        return (manager, primary, secondary);
    }

    [Fact]
    public async Task HungReadFailsOverWithinTheProviderTimeLimit()
    {
        var (manager, primary, secondary) = CreateTimeLimitedPair();
        var holon = new Holon { Id = Guid.NewGuid() };
        primary.Setup(x => x.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns(new TaskCompletionSource<OASISResult<IHolon>>().Task);
        secondary.Setup(x => x.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync(new OASISResult<IHolon>(holon));

        var load = new OASISHyperDrive(manager).RouteRequestAsync<IHolon>(new StorageOperationRequest
            { Operation = "LoadHolon", HolonId = holon.Id, PreferredProvider = ProviderType.MongoDBOASIS });
        (await Task.WhenAny(load, Task.Delay(TimeSpan.FromSeconds(30)))).Should().BeSameAs(load);

        var result = await load;
        result.IsError.Should().BeFalse(result.Message);
        result.Result.Id.Should().Be(holon.Id);
    }

    [Fact]
    public async Task HungWriteStopsAsUncertainAndIsNotReplayedElsewhere()
    {
        var (manager, primary, secondary) = CreateTimeLimitedPair();
        primary.Setup(x => x.SaveHolonAsync(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
            .Returns(new TaskCompletionSource<OASISResult<IHolon>>().Task);

        var result = await new OASISHyperDrive(manager).RouteRequestAsync<IHolon>(new StorageOperationRequest
            { Operation = "SaveHolon", Payload = new Holon { Id = Guid.NewGuid() }, PreferredProvider = ProviderType.MongoDBOASIS });

        result.IsError.Should().BeTrue();
        result.IsSaved.Should().BeFalse();
        result.ErrorCode.Should().Be("HYPERDRIVE_NATIVE_RECONCILIATION_REQUIRED");
        secondary.Invocations.Where(call => call.Method.Name.StartsWith("Save", StringComparison.Ordinal)).Should().BeEmpty();
    }

    [Fact]
    public async Task SaveWithNoReplicaTargetsReportsNoReplicationAttempts()
    {
        var (manager, primary, secondary) = CreateTimeLimitedPair(replicate: true);
        var holon = new Holon { Id = Guid.NewGuid() };
        primary.Setup(x => x.SaveHolonAsync(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
            .ReturnsAsync(new OASISResult<IHolon>(holon) { IsSaved = true });
        var router = new OASISHyperDrive(manager);

        var result = await router.RouteRequestAsync<IHolon>(new StorageOperationRequest
            { Operation = "SaveHolon", Payload = holon, PreferredProvider = ProviderType.MongoDBOASIS });

        result.IsError.Should().BeFalse(result.Message);
        router.LastReplicationDiagnostic.Attempts.Should().BeEmpty();
        secondary.Invocations.Where(call => call.Method.Name.StartsWith("Save", StringComparison.Ordinal)).Should().BeEmpty();
    }

    [Fact]
    public async Task TelemetryStoresStayTheSameSizeHoweverManyRequestsAreRecorded()
    {
        var engine = new AIOptimizationEngine();
        var analytics = new AdvancedAnalyticsEngine(CreateProviderManager());
        for (var i = 0; i < 12000; i++)
        {
            engine.RecordPerformanceData(ProviderType.MongoDBOASIS,
                new PerformanceDataPoint { Operation = "LoadHolon", Success = true, Duration = TimeSpan.FromMilliseconds(5), Timestamp = DateTime.UtcNow });
            analytics.RecordAnalyticsData(ProviderType.MongoDBOASIS,
                new AnalyticsDataPoint { Timestamp = DateTime.UtcNow, ProviderType = ProviderType.MongoDBOASIS, Success = true });
        }

        engine.HistoryCount.Should().Be(AIOptimizationEngine.MaximumHistory);
        (await analytics.GetDashboardDataAsync()).TotalRequests.Should().Be(AdvancedAnalyticsEngine.MaximumPointsPerProvider);
    }

    [Fact]
    public void LayeredRoutingOverridesAreBuiltOncePerPair()
    {
        var avatar = new ProviderRoutingOverrides(autoFailoverEnabled: true);
        var request = new ProviderRoutingOverrides(autoFailoverEnabled: false);
        var other = new ProviderRoutingOverrides(autoFailoverEnabled: true);

        var layered = ProviderRoutingOverrides.Layer(avatar, request);

        layered.AutoFailoverEnabled.Should().BeFalse();
        ProviderRoutingOverrides.Layer(avatar, request).Should().BeSameAs(layered);
        ProviderRoutingOverrides.Layer(other, request).Should().NotBeSameAs(layered);
    }
}
