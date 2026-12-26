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
using NextGenSoftware.OASIS.Common;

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
    [DataRow("not-primary", "COSMIC_REPLICA_WRITE_FAILED", "COSMIC_REPLICA_TARGET_UNREACHABLE")]
    [DataRow("recovering", "COSMIC_REPLICA_WRITE_FAILED", "COSMIC_REPLICA_TARGET_UNREACHABLE")]
    [DataRow("not-primary", "COSMIC_REPLICA_WRITE_INVALID", "COSMIC_REPLICA_TARGET_UNREACHABLE")]
    [DataRow("refused", "COSMIC_REPLICA_WRITE_FAILED", "COSMIC_REPLICA_WRITE_FAILED")]
    [DataRow("not-primary", "COSMIC_CONCURRENT_WRITE", "COSMIC_REPLICA_TARGET_UNREACHABLE")]
    [DataRow("recovering", "COSMIC_CONCURRENT_WRITE", "COSMIC_REPLICA_TARGET_UNREACHABLE")]
    [DataRow("conflict", "COSMIC_CONCURRENT_WRITE", "COSMIC_CONCURRENT_WRITE")]
    [DataRow("uncertain", "COSMIC_WRITE_RECONCILIATION_REQUIRED", "COSMIC_WRITE_RECONCILIATION_REQUIRED")]
    [DataRow("uncertain", "COSMIC_REPLICA_WRITE_FAILED", "COSMIC_REPLICA_WRITE_FAILED")]
    public void WriteMetByAnElectionIsUnreachable(string failure, string code, string expected)
    {
        var connection = new ConnectionId(new ServerId(new ClusterId(), new DnsEndPoint("127.0.0.1", 1)));
        var command = new BsonDocument("insert", "Holon");
        var answer = new BsonDocument { { "ok", 0 }, { "code", failure == "conflict" ? 112 : 1 } };
        Exception cause = failure switch
        {
            "not-primary" => new MongoNotPrimaryException(connection, command, answer),
            "recovering" => new MongoNodeIsRecoveringException(connection, command, answer),
            "uncertain" => new CosmicTransactionReconciliationRequiredException(Guid.NewGuid(),
                new MongoNotPrimaryException(connection, command, answer)),
            _ => new MongoCommandException(connection, "failed", command, answer)
        };
        // The server labels both a real conflict and an election inside a transaction this way.
        if (cause is MongoException labelled) labelled.AddErrorLabel("TransientTransactionError");

        var result = MongoDBOASIS.ClassifyReplicaWrite(new OASISResult<IEnumerable<IHolon>>
            { IsError = true, ErrorCode = code, Exception = new AggregateException(cause) });

        Assert.AreEqual(expected, result.ErrorCode);
    }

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
