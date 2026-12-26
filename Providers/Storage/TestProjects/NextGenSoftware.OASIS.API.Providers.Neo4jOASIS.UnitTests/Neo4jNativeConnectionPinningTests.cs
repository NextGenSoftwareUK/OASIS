using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.UnitTests;

/// <summary>
/// A caller's Neo4j server is reached only directly (no routing table can name other hosts) and only at addresses the native
/// connection guard resolved and checked for that very connection.
/// </summary>
[TestClass, DoNotParallelize]
public class Neo4jNativeConnectionPinningTests
{
    private static Neo4jOASIS Provider() => new("bolt://oasis.invalid:7687", "oasis", "oasis", () => null!);

    private static NativeConnection Connection(string uri) => new() { ["uri"] = uri, ["username"] = "reader", ["password"] = "pw" };

    [TestMethod]
    public async Task TheDriverConnectsToTheAddressTheGuardResolved()
    {
        using var probe = NativeConnectionProbe.ResolvingToListener();

        var result = await Provider().ListNativeDataSourcesAsync(Connection($"bolt://{probe.Host}:{probe.Port}"));

        Assert.IsTrue(result.IsError, "The probe listener answers nothing a Bolt server would.");
        Assert.IsTrue(await probe.ConnectionsAfterSettlingAsync() > 0,
            "The driver must connect to the address the guard resolved, not look the name up with the system resolver.");
    }

    [TestMethod]
    public async Task ANameThatResolvesPublicThenLoopbackIsRefusedAtConnectTime()
    {
        using var probe = NativeConnectionProbe.PublicThenLoopback();

        var result = await Provider().ListNativeDataSourcesAsync(Connection($"bolt+s://{probe.Host}:{probe.Port}"));

        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", result.ErrorCode, result.Message);
        Assert.IsTrue(probe.Lookups.Count >= 2, "The driver must resolve the name through the guard for its connection.");
        Assert.AreEqual(0, probe.Connections);
    }

    [DataTestMethod]
    [DataRow("neo4j")]
    [DataRow("neo4j+s")]
    [DataRow("neo4j+ssc")]
    [DataRow("bolt+ssc")]
    public async Task RoutingSchemesAndUncheckedCertificatesAreRefusedBeforeAnyLookup(string scheme)
    {
        using var probe = NativeConnectionProbe.PublicThenLoopback();

        var result = await Provider().ListNativeDataSourcesAsync(Connection($"{scheme}://{probe.Host}:{probe.Port}"));

        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", result.ErrorCode, result.Message);
        Assert.AreEqual(0, probe.Lookups.Count, "A refused scheme must not reach the guard or the driver.");
        Assert.AreEqual(0, probe.Connections);
    }

    [TestMethod]
    public async Task UncheckedCertificatesAreAcceptedOnlyForPrivateDevelopmentHosts()
    {
        using var probe = NativeConnectionProbe.ResolvingToListener();

        var result = await Provider().ListNativeDataSourcesAsync(Connection($"bolt+ssc://{probe.Host}:{probe.Port}"));

        Assert.AreNotEqual("NATIVE_IMPORT_CONNECTION_REFUSED", result.ErrorCode, result.Message);
        Assert.IsTrue(await probe.ConnectionsAfterSettlingAsync() > 0);
    }
}
