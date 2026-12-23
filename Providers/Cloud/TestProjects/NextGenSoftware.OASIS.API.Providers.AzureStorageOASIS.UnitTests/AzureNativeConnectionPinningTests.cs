using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.AzureStorageOASIS.UnitTests;

/// <summary>A caller's Azure Blob endpoint is reached only at addresses the native connection guard resolved and checked.</summary>
[TestClass, DoNotParallelize]
public class AzureNativeConnectionPinningTests
{
    private static NativeConnection Connection(string url) => new()
    {
        ["url"] = url, ["accountName"] = "probe", ["accountKey"] = "cHJvYmUta2V5"
    };

    [TestMethod]
    public async Task TheClientConnectsToTheAddressTheGuardResolved()
    {
        using var probe = NativeConnectionProbe.ResolvingToListener();
        var reader = new AzureStorageOASIS("UseDevelopmentStorage=true");

        var result = await reader.ListNativeDataSourcesAsync(Connection($"http://{probe.Host}:{probe.Port}/"));

        Assert.IsTrue(result.IsError, "The probe listener answers nothing a blob service would.");
        Assert.IsTrue(await probe.ConnectionsAfterSettlingAsync() > 0,
            "The connection must go to the address the guard resolved, not to a second lookup of the name.");
    }

    [TestMethod]
    public async Task ANameThatResolvesPublicThenLoopbackIsRefusedAtConnectTime()
    {
        using var probe = NativeConnectionProbe.PublicThenLoopback();
        var reader = new AzureStorageOASIS("UseDevelopmentStorage=true");

        var result = await reader.ListNativeDataSourcesAsync(Connection($"https://{probe.Host}:{probe.Port}/"));

        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", result.ErrorCode, result.Message);
        Assert.IsTrue(probe.Lookups.Count >= 2, "The connection must resolve the name through the guard again.");
        Assert.AreEqual(0, probe.Connections);
    }
}
