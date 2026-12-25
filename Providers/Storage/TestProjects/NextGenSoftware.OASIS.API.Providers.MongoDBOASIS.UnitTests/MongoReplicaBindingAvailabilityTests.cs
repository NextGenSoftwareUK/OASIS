using System.Net;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Core.Clusters;
using MongoDB.Driver.Core.Connections;
using MongoDB.Driver.Core.Servers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.UnitTests;

/// <summary>A database whose native command fails as the server would; everything else is the driver's own.</summary>
public class FailingCommandDatabase : DispatchProxy
{
    internal IMongoDatabase Real = null!;
    internal Exception Failure = null!;
    protected override object? Invoke(MethodInfo? method, object?[]? arguments)
        => method!.Name == "RunCommandAsync" ? throw Failure : method.Invoke(Real, arguments);
}

[TestClass]
public sealed class MongoReplicaBindingAvailabilityTests
{
    [DataTestMethod]
    [DataRow("not-primary", "_UNAVAILABLE")]
    [DataRow("recovering", "_UNAVAILABLE")]
    [DataRow("transient", "_UNAVAILABLE")]
    [DataRow("refused", "_INVALID")]
    [DataRow("uuid-mismatch", "_MISMATCH")]
    public async Task ElectionIsNotAnInvalidBinding(string failure, string suffix)
    {
        var real = new MongoClient("mongodb://127.0.0.1:1").GetDatabase("binding-availability");
        var uuid = Guid.NewGuid();
        var expected = (CosmicStorageIdentity)typeof(HolonRepository)
            .GetMethod("StorageIdentity", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, new object[] { real, uuid })!;
        var connection = new ConnectionId(new ServerId(new ClusterId(), new DnsEndPoint("127.0.0.1", 1)));
        var command = new BsonDocument("find", "Holon");
        var answer = new BsonDocument { { "ok", 0 }, { "code", failure == "uuid-mismatch" ? 361 : 1 } };
        MongoCommandException cause = failure switch
        {
            "not-primary" => new MongoNotPrimaryException(connection, command, answer),
            "recovering" => new MongoNodeIsRecoveringException(connection, command, answer),
            _ => new MongoCommandException(connection, "failed", command, answer)
        };
        if (failure == "transient") cause.AddErrorLabel("TransientTransactionError");
        var database = DispatchProxy.Create<IMongoDatabase, FailingCommandDatabase>();
        ((FailingCommandDatabase)(object)database).Real = real;
        ((FailingCommandDatabase)(object)database).Failure = cause;

        var refused = await Assert.ThrowsExceptionAsync<MongoReplicaStorageBindingException>(
            () => HolonRepository.ValidateReplicaStorageBindingAsync(database, null!, expected, default));

        Assert.AreEqual("COSMIC_REPLICA_STORAGE_BINDING" + suffix, refused.Code);
    }
}
