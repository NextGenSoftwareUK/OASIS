using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.IntegrationTests;

public partial class SQLLiteDBOASISIntegrationTests
{
    // Recommendation 3: a committed write's outbox replication, reported to its writer only.
    [Fact]
    public async Task ReplicationStatusFollowsTheWritesOutboxObligations()
    {
        using var provider = new SQLLiteDBOASIS(TestConnectionString); (await provider.ActivateProviderAsync()).IsError.Should().BeFalse();
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.V2,
            StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
        var providers = new ProviderManager(null, dna) { IsAutoReplicationEnabled = true, IsAutoFailOverEnabled = true, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(provider);
        var manager = new HolonManager(null, dna, providers);
        var actor = Guid.NewGuid(); var operation = Guid.NewGuid();
        var options = new CosmicWriteOptions(operation, expectedRevisions: null,
            replicationEnrollment: new HolonReplicationEnrollment("source", new[] { "target-a", "target-b" }));
        var saved = await manager.SaveHolonAsync(new Holon { Name = "replicated" }, actor, options, saveChildren: false, providerType: ProviderType.SQLLiteDBOASIS);
        saved.IsError.Should().BeFalse(saved.Message + saved.Exception);

        var pending = await manager.ReadReplicationStatusAsync(operation, actor, TimeSpan.Zero, ProviderType.SQLLiteDBOASIS);
        pending.IsError.Should().BeFalse(pending.Message + pending.Exception);
        pending.Result.Status.Should().Be("pending");
        pending.Result.Targets.Select(target => target.TargetId).Should().BeEquivalentTo("target-a", "target-b");

        var outbox = new SqliteHolonReplicationOutbox(TestConnectionString, new OutboxClock());
        foreach (var target in new[] { "target-a", "target-b" })
        {
            var claim = (await outbox.ClaimNextAsync(target, "worker", TimeSpan.FromMinutes(1))).Result;
            claim.OperationId.Should().Be(operation);
            (await outbox.FinishAsync(claim, HolonDeliveryOutcome.Completed)).Result.Should().BeTrue();
        }
        var complete = await manager.ReadReplicationStatusAsync(operation, actor, TimeSpan.FromSeconds(1), ProviderType.SQLLiteDBOASIS);
        complete.Result.Status.Should().Be("complete");
        complete.Result.Targets.Should().OnlyContain(target => target.State == HolonDeliveryState.Completed && target.AttemptCount == 1);

        (await manager.ReadReplicationStatusAsync(operation, Guid.NewGuid(), TimeSpan.Zero, ProviderType.SQLLiteDBOASIS))
            .ErrorCode.Should().Be("COSMIC_REPLICATION_STATUS_FORBIDDEN");
        (await manager.ReadReplicationStatusAsync(Guid.NewGuid(), actor, TimeSpan.Zero, ProviderType.SQLLiteDBOASIS))
            .Result.Status.Should().Be("notReplicated");
    }
}
