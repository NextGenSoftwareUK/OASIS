using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Providers.RedisOASIS;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.RedisOASIS.UnitTests;

/// <summary>A caller's Redis host is resolved once, through the native connection guard, and the client connects to that address.</summary>
[TestClass, DoNotParallelize]
public class RedisNativeConnectionPinningTests
{
    [TestMethod]
    public async Task TheClientConnectsToTheAddressTheGuardResolved()
    {
        using var probe = NativeConnectionProbe.ResolvingToListener();
        var reader = new RedisOASIS("reader.invalid:6379");
        var connection = new NativeConnection { ["host"] = probe.Host, ["port"] = probe.Port.ToString(), ["patterns"] = "user:*",
            ["password"] = "probe-password" };

        var result = await reader.ListNativeDataSourcesAsync(connection);

        Assert.IsTrue(result.IsError, "The probe listener answers nothing Redis would.");
        Assert.AreEqual(1, probe.Lookups.Count, "The name is looked up once, by the guard.");
        Assert.IsTrue(await probe.ConnectionsAfterSettlingAsync() > 0,
            "The client must connect to the address the guard resolved, not look the name up again.");
    }
}
