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
}
