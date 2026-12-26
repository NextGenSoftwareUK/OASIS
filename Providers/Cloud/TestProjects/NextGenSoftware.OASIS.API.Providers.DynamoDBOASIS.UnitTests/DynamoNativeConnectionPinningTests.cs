using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS.UnitTests;

/// <summary>
/// A development DynamoDB endpoint (accepted only with private addresses allowed) is reached at the address the native
/// connection guard resolved: the SDK never looks the name up again.
/// </summary>
[TestClass, DoNotParallelize]
public class DynamoNativeConnectionPinningTests
{
    [TestMethod]
    public async Task TheClientConnectsToTheAddressTheGuardResolved()
    {
        using var probe = NativeConnectionProbe.ResolvingToListener();
        var reader = new DynamoDBOASIS("unused", "unused", "us-east-1", "http://127.0.0.1:9");
        var connection = new NativeConnection
        {
            ["region"] = "us-east-1", ["accountId"] = "123456789012", ["endpoint"] = $"http://{probe.Host}:{probe.Port}/",
            ["accessKeyId"] = "probe", ["secretAccessKey"] = "probe-secret"
        };

        var result = await reader.ListNativeDataSourcesAsync(connection);

        Assert.IsTrue(result.IsError, "The probe listener answers nothing DynamoDB would.");
        Assert.IsTrue(await probe.ConnectionsAfterSettlingAsync() > 0,
            "The connection must go to the address the guard resolved, not to a second lookup of the name.");
    }
}
