using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Sqlite = NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS.IntegrationTests;

/// <summary>Recommendation 3 on a disposable CI DynamoDB Local: a write enrolled over an explicit bound route (DynamoDB source,
/// temporary SQLite target) reports its outbox obligation through HolonManager.ReadReplicationStatusAsync.</summary>
[TestClass, DoNotParallelize]
public class DynamoReplicationStatusNativeTests
{
    [TestMethod]
    public async Task BoundRouteWriteReportsPendingThenCompleteToItsWriter()
    {
        var endpoint = Environment.GetEnvironmentVariable("OASIS_DYNAMO_CQL_BREADTH_ENDPOINT");
        if (string.IsNullOrEmpty(endpoint)) Assert.Inconclusive("Disposable CI DynamoDB Local endpoint required.");
        var directory = Path.Combine(Path.GetTempPath(), "oasis-dynamo-replication-status-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var source = new DynamoDBOASIS("replicationstatus", "replicationstatus", "us-east-1", endpoint);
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

            // DynamoDB has no destination catalogue, so it cannot plan routed replication; enrol one explicit bound route.
            var sourceBinding = await HolonReplicationRouteBinding.CapturePinnedAsync(source);
            var route = new HolonReplicationRouteBinding(sourceBinding, await HolonReplicationRouteBinding.CapturePinnedAsync(target),
                HolonReplicationRoutes.DefaultPolicyBinding);
            var enrollment = new HolonReplicationEnrollment(route.SourceId, new[] { route.TargetId }, sourceBinding, new[] { route });
            var saved = await manager.SaveOwnedHolonAsync(new Holon { Name = "replicated over a bound route" }, actor,
                new CosmicWriteOptions(operation, expectedRevisions: null, replicationEnrollment: enrollment),
                saveChildren: false, providerType: ProviderType.DynamoDBOASIS);
            Assert.IsFalse(saved.IsError, saved.Message + saved.Exception);

            var pending = await manager.ReadReplicationStatusAsync(operation, actor, TimeSpan.Zero, ProviderType.DynamoDBOASIS);
            Assert.IsFalse(pending.IsError, pending.ErrorCode + " " + pending.Message + pending.Exception);
            Assert.AreEqual("pending", pending.Result.Status);
            var targetId = pending.Result.Targets.Single().TargetId;

            var storage = await HolonReplicationRouteBinding.CapturePinnedAsync(source);
            var outbox = source.GetBoundHolonReplicationOutbox(storage).Result;
            var claim = (await outbox.ClaimNextAsync(targetId, "status-test", TimeSpan.FromMinutes(1))).Result;
            Assert.AreEqual(operation, claim.OperationId);
            Assert.IsTrue((await outbox.FinishAsync(claim, HolonDeliveryOutcome.Completed)).Result);

            var complete = await manager.ReadReplicationStatusAsync(operation, actor, TimeSpan.FromSeconds(1), ProviderType.DynamoDBOASIS);
            Assert.IsFalse(complete.IsError, complete.ErrorCode + " " + complete.Message);
            Assert.AreEqual("complete", complete.Result.Status);
            Assert.AreEqual(1, complete.Result.Targets.Single().AttemptCount);
            Assert.AreEqual("COSMIC_REPLICATION_STATUS_FORBIDDEN",
                (await manager.ReadReplicationStatusAsync(operation, Guid.NewGuid(), TimeSpan.Zero, ProviderType.DynamoDBOASIS)).ErrorCode);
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
