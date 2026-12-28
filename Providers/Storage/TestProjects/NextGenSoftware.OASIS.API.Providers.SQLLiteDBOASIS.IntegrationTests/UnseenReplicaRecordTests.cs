using System.IO;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.IntegrationTests;

public class UnseenReplicaRecordTests
{
    [Fact]
    [Trait("Category", "UnseenReplicaRecord")]
    public async Task SqliteReplicaTakesALaterVersionOfARecordItHasNeverSeen()
    {
        var folder = Directory.CreateTempSubdirectory("unseen-replica-target-");
        try
        {
            using var target = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "target.db")};Pooling=False");
            await UnseenReplicaRecordScenario.RunAsync(target, ProviderType.SQLLiteDBOASIS);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    [Trait("Category", "UnseenReplicaRecord")]
    public async Task SqliteRefusesAChangedNameUnderTheHeldVersionId()
    {
        var folder = Directory.CreateTempSubdirectory("held-replica-target-");
        try
        {
            var file = Path.Combine(folder.FullName, "target.db");
            using var target = new SQLLiteDBOASIS($"Data Source={file};Pooling=False");
            await UnseenReplicaRecordScenario.HeldVersionIdWithChangedNameIsRefusedAsync(target, async () =>
            {
                await using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={file};Mode=ReadOnly;Pooling=False");
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT (SELECT group_concat(HolonId||SnapshotDigest||ProviderRevisionId) FROM CosmicReplicaHead)"
                    + "||'/'||(SELECT count(*) FROM CosmicWriteReceipt)||'/'||(SELECT count(*) FROM CosmicHolonRevision)";
                var stored = await command.ExecuteScalarAsync() as string;
                Assert.NotNull(stored);
                return stored!;
            });
        }
        finally { folder.Delete(true); }
    }
}
