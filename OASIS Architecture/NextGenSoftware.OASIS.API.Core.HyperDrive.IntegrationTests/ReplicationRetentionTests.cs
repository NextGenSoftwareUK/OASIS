using System;
using System.IO;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using Xunit;
using SqliteProvider = NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>Retention removes an operation only once every target has confirmed it and the period has passed.</summary>
public class ReplicationRetentionTests
{
    [Fact]
    public async Task SqlitePurgesOnlyOperationsEveryTargetConfirmed()
    {
        var directory = Directory.CreateTempSubdirectory("oasis-retention-").FullName;
        var source = new SqliteProvider($"Data Source={Path.Combine(directory, "source.db")};Pooling=False");
        try
        {
            Assert.False((await source.ActivateProviderAsync()).IsError);
            var enrollment = new HolonReplicationEnrollment("retention-source", new[] { "a", "b" });
            async Task Write()
            {
                var row = new Holon { Id = Guid.NewGuid(), Name = "retained" };
                var request = new ConditionalHolonWriteRequest(new ConditionalHolonWrite(Guid.NewGuid(), Guid.NewGuid(),
                    ProviderType.SQLLiteDBOASIS, new[] { new HolonWriteCondition(row.Id, null) }, enrollment),
                    ConditionalHolonOperation.Save, new[] { row }, saveChildren: false);
                var saved = await source.ExecuteReplicatingHolonWriteAsync(request, enrollment);
                Assert.False(saved.IsError, saved.Message + saved.Exception);
            }
            await Write(); // confirmed by both targets
            await Write(); // confirmed by "a", blocked on "b"
            var identity = await source.CaptureStorageIdentityAsync();
            Assert.False(identity.IsError, identity.Message);
            var bound = source.GetBoundHolonReplicationOutbox(identity.Result);
            Assert.False(bound.IsError, bound.Message);
            var outbox = bound.Result;
            var retention = Assert.IsAssignableFrom<IHolonReplicationOutboxRetention>(outbox);
            async Task Finish(string target, HolonDeliveryOutcome outcome)
            {
                var claim = await outbox.ClaimNextAsync(target, "retention-test", TimeSpan.FromMinutes(1));
                Assert.NotNull(claim.Result);
                var finished = await outbox.FinishAsync(claim.Result, outcome,
                    outcome == HolonDeliveryOutcome.Completed ? null : "TEST_BLOCKED");
                Assert.False(finished.IsError, finished.Message);
            }
            async Task<int> Purge(DateTime before)
            {
                var purged = await retention.PurgeConfirmedAsync(before, 10);
                Assert.False(purged.IsError, purged.Message + purged.Exception);
                return purged.Result;
            }

            await Finish("a", HolonDeliveryOutcome.Completed);
            Assert.Equal(0, await Purge(DateTime.UtcNow.AddMinutes(1))); // "b" has not confirmed
            await Finish("b", HolonDeliveryOutcome.Completed);
            await Finish("a", HolonDeliveryOutcome.Completed);
            await Finish("b", HolonDeliveryOutcome.ReconciliationRequired);
            Assert.Equal(0, await Purge(DateTime.UtcNow.AddDays(-1))); // still inside the period
            Assert.Equal(1, await Purge(DateTime.UtcNow.AddMinutes(1)));
            Assert.Equal(0, await Purge(DateTime.UtcNow.AddMinutes(1))); // the blocked one stays
            var blocked = await outbox.ClaimNextAsync("b", "retention-test", TimeSpan.FromMinutes(1));
            Assert.Null(blocked.Result);
            Assert.Contains("reconciliation", blocked.Message);
        }
        finally
        {
            await source.DeActivateProviderAsync();
            Directory.Delete(directory, true);
        }
    }
}
