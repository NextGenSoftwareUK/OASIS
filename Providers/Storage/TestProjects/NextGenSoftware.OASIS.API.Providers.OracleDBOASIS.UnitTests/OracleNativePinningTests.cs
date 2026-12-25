using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.OASISBootLoader;

namespace NextGenSoftware.OASIS.API.Providers.OracleDBOASIS.UnitTests;

/// <summary>
/// The driver has no certificate callback, so the reader connects to the address it checked (never to the name a second time)
/// and has the driver check the server certificate against a DN the caller names.
/// </summary>
[TestClass]
public sealed class OracleNativePinningTests
{
    private static NativeConnection Connection(params (string Key, string Value)[] extra)
    {
        var connection = new NativeConnection
        {
            ["host"] = "db.example.com", ["serviceName"] = "ORCL", ["username"] = "reader", ["password"] = "secret"
        };
        foreach (var (key, value) in extra) connection[key] = value;
        return connection;
    }

    private static OracleDBOASIS Provider() => OracleProviderFactory.Create(null!, "Data Source=owned-not-connected");

    [TestMethod]
    public void ATlsConnectionWithoutAServerCertificateDnIsRefused()
    {
        var refused = Assert.ThrowsException<NativeConnectionRefusedException>(() => Provider().DescribeNativeConnection(Connection()));
        StringAssert.Contains(refused.Message, "serverCertDn");
    }

    [DataTestMethod]
    [DataRow("CN=a\")(HOST=evil")]
    [DataRow("CN=db(example)")]
    [DataRow("x")]
    public void AServerCertificateDnThatCouldChangeTheDescriptorIsRefused(string dn)
    {
        Assert.ThrowsException<NativeConnectionRefusedException>(() => Provider().DescribeNativeConnection(Connection(("serverCertDn", dn))));
    }

    [TestMethod]
    public void AValidServerCertificateDnIsAccepted()
    {
        var description = Provider().DescribeNativeConnection(Connection(("serverCertDn", "CN=db.example.com,O=Example,C=US")));
        Assert.AreEqual("oracle://db.example.com:2484/ORCL/READER", description);
    }

    [TestMethod]
    public void TheDescriptorConnectsToThePinnedAddressAndNamesTheCertificateDn()
    {
        var descriptor = OracleDBOASIS.NativeDescriptor("tcps", "203.0.113.9", 2484, "ORCL", "CN=db.example.com");

        StringAssert.Contains(descriptor, "(HOST=203.0.113.9)");
        StringAssert.Contains(descriptor, "(SSL_SERVER_DN_MATCH=TRUE)");
        StringAssert.Contains(descriptor, "(SSL_SERVER_CERT_DN=\"CN=db.example.com\")");
        Assert.IsFalse(descriptor.Contains("db.example.com)(PORT"), "the descriptor must not carry the host name to connect to");
    }

    [TestMethod]
    public void AnIpv6AddressIsWrittenInBrackets()
    {
        StringAssert.Contains(OracleDBOASIS.NativeDescriptor("tcps", "2001:4860::1", 2484, "ORCL", "CN=db.example.com"), "(HOST=[2001:4860::1])");
    }
    [TestMethod]
    public async Task APlainTcpTargetIsPinnedToTheCheckedAddressLikeATlsOne()
    {
        // An address literal resolves to itself: the connection goes to this address, never to a name the driver resolves again.
        var pinned = await OracleDBOASIS.PinnedHostAsync("203.0.113.9", CancellationToken.None);
        var descriptor = OracleDBOASIS.NativeDescriptor("tcp", pinned, 1521, "ORCL", "");

        Assert.AreEqual("203.0.113.9", pinned);
        StringAssert.Contains(descriptor, "(PROTOCOL=tcp)(HOST=203.0.113.9)");
    }

    [TestMethod]
    public async Task APinnedHostIsRefusedWhenItIsAnInternalAddress()
    {
        await Assert.ThrowsExceptionAsync<NativeConnectionRefusedException>(() => OracleDBOASIS.PinnedHostAsync("169.254.169.254", CancellationToken.None));
    }
}
