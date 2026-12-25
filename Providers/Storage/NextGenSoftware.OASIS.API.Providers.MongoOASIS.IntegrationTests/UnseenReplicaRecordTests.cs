using System;
using System.Threading.Tasks;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.MongoOASIS.IntegrationTests;

public sealed class UnseenReplicaRecordTests
{
    [Fact]
    [Trait("Category", "UnseenReplicaRecord")]
    public async Task MongoReplicaTakesALaterVersionOfARecordItHasNeverSeen()
    {
        var uri = Environment.GetEnvironmentVariable("OASIS_UNSEEN_REPLICA_MONGO")
            ?? throw new InvalidOperationException("OASIS_UNSEEN_REPLICA_MONGO must name a disposable MongoDB replica set.");
        var database = "unseen_replica_" + Guid.NewGuid().ToString("N");
        try { await UnseenReplicaRecordScenario.RunAsync(new MongoDBOASIS.MongoDBOASIS(uri, database), ProviderType.MongoDBOASIS); }
        finally { await new MongoClient(uri).DropDatabaseAsync(database); }
    }
}
