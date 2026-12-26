using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS.UnitTests;

/// <summary>A caller's PostgreSQL host is resolved once, through the native connection guard, and Npgsql connects to that address.</summary>
[TestClass, DoNotParallelize]
public class PostgreSqlNativeConnectionPinningTests
{
    [TestMethod]
    public async Task TheDriverConnectsToTheAddressTheGuardResolved()
    {
        using var probe = NativeConnectionProbe.ResolvingToListener();
        var reader = new PostgreSQLOASIS("Host=reader.invalid");
        var connection = new NativeConnection
        {
            ["host"] = probe.Host, ["port"] = probe.Port.ToString(), ["database"] = "probe",
            ["username"] = "probe", ["password"] = "probe-password"
        };

        var result = await reader.ListNativeDataSourcesAsync(connection);

        Assert.IsTrue(result.IsError, "The probe listener answers nothing PostgreSQL would.");
        Assert.AreEqual(1, probe.Lookups.Count, "The name is looked up once, by the guard.");
        Assert.IsTrue(await probe.ConnectionsAfterSettlingAsync() > 0,
            "Npgsql must connect to the address the guard resolved, not look the name up again.");
    }
}
