using System.Reflection;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.NEAROASIS.UnitTests;

/// <summary>
/// The NEAR network identity (RPC endpoint, network id, contract) comes only from the provider's configuration. Request
/// arguments cannot replace it, the same rule the Sui and Cosmos SDK clients apply. The bridge here is a local script that
/// echoes what it was sent; nothing touches a network.
/// </summary>
[TestClass][DoNotParallelize]
public sealed class NearNetworkIdentityTests
{
    private static readonly Type ServiceType =
        typeof(NEAROASIS).Assembly.GetType("NextGenSoftware.OASIS.API.Providers.NEAROASIS.NearSdkService")!;

    private static object Service() => Activator.CreateInstance(ServiceType, new object[]
    {
        "http://127.0.0.1:1/configured-rpc", "configured-network", "configured.near", "sender.near", "controlled-key", "node",
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "echo-identity.mjs")
    })!;

    private static async Task<JsonElement> InvokeAsync(object service, string operation, object args)
    {
        var method = ServiceType.GetMethod("InvokeAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        using var document = await (Task<JsonDocument>)method.Invoke(service, new object?[] { operation, args, CancellationToken.None })!;
        return document.RootElement.Clone();
    }

    [TestMethod]
    public async Task TheBridgeIsSentTheConfiguredIdentity()
    {
        var sent = await InvokeAsync(Service(), "probe", new { prefix = "" });

        Assert.AreEqual("http://127.0.0.1:1/configured-rpc", sent.GetProperty("rpcEndpoint").GetString());
        Assert.AreEqual("configured-network", sent.GetProperty("networkId").GetString());
        Assert.AreEqual("configured.near", sent.GetProperty("contractId").GetString());
    }

    [TestMethod]
    public async Task ArgumentsCarryingADifferentNetworkIdAreRejected()
    {
        await Assert.ThrowsExceptionAsync<ArgumentException>(() => InvokeAsync(Service(), "probe", new { networkId = "mainnet" }));
    }

    [TestMethod]
    public async Task ArgumentsCannotReplaceTheEndpointContractOrOperation()
    {
        await Assert.ThrowsExceptionAsync<ArgumentException>(() => InvokeAsync(Service(), "probe", new { rpcEndpoint = "http://127.0.0.1:2/other" }));
        await Assert.ThrowsExceptionAsync<ArgumentException>(() => InvokeAsync(Service(), "probe", new { contractId = "other.near" }));
        await Assert.ThrowsExceptionAsync<ArgumentException>(() => InvokeAsync(Service(), "probe", new { operation = "transfer" }));
    }
}
