using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.PlanetScaleOASIS.UnitTests;

/// <summary>A caller's MySQL host is resolved once, through the native connection guard, and the driver connects to that address.</summary>
[TestClass, DoNotParallelize]
public class PlanetScaleNativeConnectionPinningTests
{
    [TestMethod]
    public async Task TheDriverConnectsToTheAddressTheGuardResolved()
    {
        using var probe = NativeConnectionProbe.ResolvingToListener();
        var reader = new PlanetScaleOASIS("Server=reader.invalid");
        var connection = new NativeConnection
        {
            ["host"] = probe.Host, ["port"] = probe.Port.ToString(), ["database"] = "probe",
            ["username"] = "probe", ["password"] = "probe-password"
        };

        var result = await reader.ListNativeDataSourcesAsync(connection);

        Assert.IsTrue(result.IsError, "The probe listener answers nothing MySQL would.");
        Assert.AreEqual(1, probe.Lookups.Count, "The name is looked up once, by the guard.");
        Assert.IsTrue(await probe.ConnectionsAfterSettlingAsync() > 0,
            "The driver must connect to the address the guard resolved, not look the name up again.");
    }
}
