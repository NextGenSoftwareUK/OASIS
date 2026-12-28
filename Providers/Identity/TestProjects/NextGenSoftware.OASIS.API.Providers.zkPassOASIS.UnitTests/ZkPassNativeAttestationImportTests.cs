using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.zkPassOASIS.UnitTests;

[TestClass]
public sealed class ZkPassNativeAttestationImportTests
{
    private static string Key()
    {
        var key = Environment.GetEnvironmentVariable("OASIS_BLOCKSCOUT_API_KEY");
        Assert.IsFalse(string.IsNullOrWhiteSpace(key), "NOT RUN: set OASIS_BLOCKSCOUT_API_KEY.");
        return key;
    }

    [TestMethod]
    public async Task RefusesToReadWithoutTheCallersBlockscoutKeyAndSaysHowToSupplyIt()
    {
        var connection = new NativeConnection { ["transactionHashes"] = "0x" + new string('1', 64) };
        var result = await new ZkPassNativeAttestationReader().ListNativeDataSourcesAsync(connection);
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", result.ErrorCode);
        StringAssert.Contains(result.Message, "Supply apiKey");
        Assert.IsFalse(result.Message.Contains("://api.", StringComparison.Ordinal), result.Message);
    }

    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsConfirmedSepoliaAttestationsAndProjectsVerifiedFacts()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "zkpass-sepolia-attestations";
        const string firstHash = "0xa3a9ee047af5fa7540f48ea9b4f815dbfb83f80c9351aef70cbfaa73408823ad";
        const string secondHash = "0xcc2328dcfdb849ff967e0d9e4dfbfcadf44a01cf76161aefbcb8e9cc26ce8641";
        const string thirdHash = "0xedab49d2c2fb8957156950b911956c1b241a0f5bd35426453121c9ceb730da23";
        var connection = new NativeConnection { ["transactionHashes"] = thirdHash + "," + firstHash + "," + secondHash, ["apiKey"] = Key() };
        var reader = new ZkPassNativeAttestationReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstHash, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var rest = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 2, connection);
        Assert.IsFalse(rest.IsError, rest.Message);
        CollectionAssert.AreEqual(new[] { secondHash, thirdHash }, rest.Result.Records.Select(row => row.NativeKey).ToArray());
        Assert.IsNull(rest.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "ZkPassAttestationTransaction", firstHash,
            ["ZkPassAttestationBlock", "ZkPassSignatureVerified"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var row = query.Result.Single();
        Assert.AreEqual(firstHash, row.NativeKey);
        Assert.AreEqual(6820829UL, row.Fields["ZkPassAttestationBlock"]);
        Assert.AreEqual(true, row.Fields["ZkPassSignatureVerified"]);
        Assert.IsFalse(row.Fields.ContainsKey("ZkPassAttestationTransaction"));

        var narrowed = new NativeConnection { ["transactionHashes"] = firstHash, ["apiKey"] = Key() };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, narrowed)).IsError);
        var missing = new NativeConnection { ["transactionHashes"] = "0x" + new string('0', 64), ["apiKey"] = Key() };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, null, 1, missing)).IsError);
    }
}
