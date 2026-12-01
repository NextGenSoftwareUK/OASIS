using Xunit;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Sqlite = NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.IPFSOASIS.IntegrationTests;

/// <summary>Recommendation 3 on a disposable CI IPFS: a write enrolled over an explicit bound route (IPFS source,
/// temporary SQLite target) reports its outbox obligation through HolonManager.ReadReplicationStatusAsync.</summary>
[Collection("IPFS native")]
public class IpfsReplicationStatusNativeTests
{
    [Fact]
    public async Task BoundRouteWriteReportsPendingThenCompleteToItsWriter()
    {
        var endpoint = Environment.GetEnvironmentVariable("IPFSOASIS_TEST_API");
        if (string.IsNullOrEmpty(endpoint)) return; // Runs only against the disposable CI Kubo node.
        var directory = Path.Combine(Path.GetTempPath(), "oasis-ipfsreplicationstatusnativetests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var ipfsDna = new OASISDNA();
            ipfsDna.OASIS.StorageProviders = new StorageProviderSettings { IPFSOASIS = new IPFSOASISSettings { ConnectionString = endpoint } };
            var source = new IPFSOASIS(ipfsDna, Path.Combine(directory, "ipfs-dna.json"));
            var target = new Sqlite("Data Source=" + Path.Combine(directory, "target.db"));
            Assert.False((await source.ActivateProviderAsync()).IsError);
            Assert.False((await target.ActivateProviderAsync()).IsError);
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
            var registry = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
            registry.RegisterProvider(source);
            registry.RegisterProvider(target);
            var manager = new HolonManager(null, dna, registry);
            var actor = Guid.NewGuid(); var operation = Guid.NewGuid();

            // IPFS has no destination catalogue, so it cannot plan routed replication; enrol one explicit bound route.
            // A catalogue has no durable identity to bind until something has been published to it.
            var seed = await manager.SaveHolonAsync(new Holon { Name = "catalogue seed" }, saveChildren: false, providerType: ProviderType.IPFSOASIS);
            Assert.False(seed.IsError, seed.Message + seed.Exception);
            var sourceBinding = await HolonReplicationRouteBinding.CapturePinnedAsync(source);
            var route = new HolonReplicationRouteBinding(sourceBinding, await HolonReplicationRouteBinding.CapturePinnedAsync(target),
                HolonReplicationRoutes.DefaultPolicyBinding);
            var enrollment = new HolonReplicationEnrollment(route.SourceId, new[] { route.TargetId }, sourceBinding, new[] { route });
            var saved = await manager.SaveOwnedHolonAsync(new Holon { Name = "replicated over a bound route" }, actor,
                new CosmicWriteOptions(operation, expectedRevisions: null, replicationEnrollment: enrollment),
                saveChildren: false, providerType: ProviderType.IPFSOASIS);
            Assert.False(saved.IsError, saved.Message + saved.Exception);

            var pending = await manager.ReadReplicationStatusAsync(operation, actor, TimeSpan.Zero, ProviderType.IPFSOASIS);
            Assert.False(pending.IsError, pending.ErrorCode + " " + pending.Message + pending.Exception);
            Assert.Equal("pending", pending.Result.Status);
            var targetId = pending.Result.Targets.Single().TargetId;

            var storage = await HolonReplicationRouteBinding.CapturePinnedAsync(source);
            var outbox = source.GetBoundHolonReplicationOutbox(storage).Result;
            var claim = (await outbox.ClaimNextAsync(targetId, "status-test", TimeSpan.FromMinutes(1))).Result;
            Assert.Equal(operation, claim.OperationId);
            Assert.True((await outbox.FinishAsync(claim, HolonDeliveryOutcome.Completed)).Result);

            var complete = await manager.ReadReplicationStatusAsync(operation, actor, TimeSpan.FromSeconds(1), ProviderType.IPFSOASIS);
            Assert.False(complete.IsError, complete.ErrorCode + " " + complete.Message);
            Assert.Equal("complete", complete.Result.Status);
            Assert.Equal(1, complete.Result.Targets.Single().AttemptCount);
            Assert.Equal("COSMIC_REPLICATION_STATUS_FORBIDDEN",
                (await manager.ReadReplicationStatusAsync(operation, Guid.NewGuid(), TimeSpan.Zero, ProviderType.IPFSOASIS)).ErrorCode);
            await target.DeActivateProviderAsync();
            await source.DeActivateProviderAsync();
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }
}
