using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ArweaveOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public class ArweaveNativeDataTests
{
    [TestMethod]
    public async Task WalletTransactionsPageAndVirtuallyMapOnTheNativeGateway()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var gateway = new Uri(Environment.GetEnvironmentVariable("OASIS_TRACK4_ARWEAVE_GATEWAY")
            ?? throw new InvalidOperationException("The disposable arlocal fixture is required."));
        Assert.IsTrue(gateway.IsLoopback);
        var owner = Environment.GetEnvironmentVariable("OASIS_TRACK4_ARWEAVE_OWNER")
            ?? throw new InvalidOperationException("The disposable wallet address is required.");
        var firstId = Environment.GetEnvironmentVariable("OASIS_TRACK4_ARWEAVE_FIRST")
            ?? throw new InvalidOperationException("The first signed transaction is required.");
        var secondId = Environment.GetEnvironmentVariable("OASIS_TRACK4_ARWEAVE_SECOND")
            ?? throw new InvalidOperationException("The second signed transaction is required.");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            INativeDataQueryProvider reader = new ArweaveOASIS();
            var connection = new NativeConnection { ["gatewayUrl"] = gateway.AbsoluteUri, ["owners"] = owner };
            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(owner, sources.Result.Single().Name);

            var first = await reader.ReadNativeRecordsAsync(owner, null, 1, connection);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual(firstId, first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(owner, first.Result.ContinuationToken, 1, connection);
            Assert.IsFalse(second.IsError, second.Message);
            var original = second.Result.Records.Single();
            Assert.AreEqual(secondId, original.NativeKey);

            var query = await reader.QueryNativeRecordsAsync(owner, "dataSize", 7L, new[] { "blockHeight" }, 1, connection);
            Assert.IsFalse(query.IsError, query.Message);
            var matched = query.Result.Single();
            Assert.AreEqual(original.NativeKey, matched.NativeKey);
            Assert.AreEqual(original.Fields["blockHeight"], matched.Fields.Single().Value);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }
}
