using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using Provider = NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.UnitTests;

/// <summary>A transaction whose every query fails as the driver would report it.</summary>
public class FailingTransaction : DispatchProxy
{
    internal Exception Failure = null!;
    protected override object? Invoke(MethodInfo? method, object?[]? arguments) => throw Failure;
}

[TestClass]
public sealed class Neo4jReplicaBindingAvailabilityTests
{
    [DataTestMethod]
    [DataRow("unavailable", "_UNAVAILABLE")]
    [DataRow("expired", "_UNAVAILABLE")]
    [DataRow("refused", "_INVALID")]
    public async Task LeaderChangeIsNotAnInvalidBinding(string failure, string suffix)
    {
        var transaction = DispatchProxy.Create<IAsyncTransaction, FailingTransaction>();
        ((FailingTransaction)(object)transaction).Failure = failure switch
        {
            "unavailable" => new ServiceUnavailableException("no server"),
            "expired" => new SessionExpiredException("no longer the leader"),
            _ => new ClientException("refused")
        };
        var expected = new CosmicStorageIdentity(ProviderType.Neo4jOASIS, new string('A', 64), Guid.NewGuid());

        var refused = await Assert.ThrowsExceptionAsync<Provider.NeoReplicaStorageBindingException>(
            () => Provider.ValidateNativeStorageBindingAsync(transaction, expected, new Uri("neo4j://127.0.0.1:1"),
                default, "COSMIC_REPLICA_STORAGE_BINDING"));

        Assert.AreEqual("COSMIC_REPLICA_STORAGE_BINDING" + suffix, refused.Code);
    }
}
