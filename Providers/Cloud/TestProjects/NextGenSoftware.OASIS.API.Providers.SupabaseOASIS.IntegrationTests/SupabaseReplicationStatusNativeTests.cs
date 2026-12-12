using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Sqlite = NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.SupabaseOASIS.IntegrationTests;

/// <summary>Recommendation 3 on a disposable CI Supabase: a write enrolled over an explicit bound route (Supabase source,
/// temporary SQLite target) reports its outbox obligation through HolonManager.ReadReplicationStatusAsync.</summary>
[TestClass, DoNotParallelize]
public class SupabaseReplicationStatusNativeTests
{
    [TestMethod]
    public async Task BoundRouteWriteReportsPendingThenCompleteToItsWriter()
    {
        var endpoint = Environment.GetEnvironmentVariable("OASIS_SUPABASE_FIRST_POSTGREST");
        var key = Environment.GetEnvironmentVariable("OASIS_SUPABASE_FIRST_JWT");
        if (string.IsNullOrEmpty(endpoint) || string.IsNullOrEmpty(key)) Assert.Inconclusive("Disposable CI PostgREST endpoint and key required.");
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var directory = Path.Combine(Path.GetTempPath(), "oasis-supabasereplicationstatusnativetests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var source = new SupabaseOASIS(endpoint, key, http, "");
            var target = new Sqlite("Data Source=" + Path.Combine(directory, "target.db"));
            Assert.IsFalse((await source.ActivateProviderAsync()).IsError);
            Assert.IsFalse((await target.ActivateProviderAsync()).IsError);
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
            var registry = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
            registry.RegisterProvider(source);
            registry.RegisterProvider(target);
            var manager = new HolonManager(null, dna, registry);
            var actor = Guid.NewGuid(); var operation = Guid.NewGuid();

            // Supabase has no destination catalogue, so it cannot plan routed replication; enrol one explicit bound route.
            var sourceBinding = await HolonReplicationRouteBinding.CapturePinnedAsync(source);
            var route = new HolonReplicationRouteBinding(sourceBinding, await HolonReplicationRouteBinding.CapturePinnedAsync(target),
                HolonReplicationRoutes.DefaultPolicyBinding);
            var enrollment = new HolonReplicationEnrollment(route.SourceId, new[] { route.TargetId }, sourceBinding, new[] { route });
            var saved = await manager.SaveOwnedHolonAsync(new Holon { Name = "replicated over a bound route" }, actor,
                new CosmicWriteOptions(operation, expectedRevisions: null, replicationEnrollment: enrollment),
                saveChildren: false, providerType: ProviderType.SupabaseOASIS);
            Assert.IsFalse(saved.IsError, saved.Message + saved.Exception);

            var pending = await manager.ReadReplicationStatusAsync(operation, actor, TimeSpan.Zero, ProviderType.SupabaseOASIS);
            Assert.IsFalse(pending.IsError, pending.ErrorCode + " " + pending.Message + pending.Exception);
            Assert.AreEqual("pending", pending.Result.Status);
            var targetId = pending.Result.Targets.Single().TargetId;

            var storage = await HolonReplicationRouteBinding.CapturePinnedAsync(source);
            var outbox = source.GetBoundHolonReplicationOutbox(storage).Result;
            var claim = (await outbox.ClaimNextAsync(targetId, "status-test", TimeSpan.FromMinutes(1))).Result;
            Assert.AreEqual(operation, claim.OperationId);
            Assert.IsTrue((await outbox.FinishAsync(claim, HolonDeliveryOutcome.Completed)).Result);

            var complete = await manager.ReadReplicationStatusAsync(operation, actor, TimeSpan.FromSeconds(1), ProviderType.SupabaseOASIS);
            Assert.IsFalse(complete.IsError, complete.ErrorCode + " " + complete.Message);
            Assert.AreEqual("complete", complete.Result.Status);
            Assert.AreEqual(1, complete.Result.Targets.Single().AttemptCount);
            Assert.AreEqual("COSMIC_REPLICATION_STATUS_FORBIDDEN",
                (await manager.ReadReplicationStatusAsync(operation, Guid.NewGuid(), TimeSpan.Zero, ProviderType.SupabaseOASIS)).ErrorCode);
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
