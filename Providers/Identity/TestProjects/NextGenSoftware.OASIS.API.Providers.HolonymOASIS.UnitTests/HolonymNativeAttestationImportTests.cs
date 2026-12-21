using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.HolonymOASIS.UnitTests;

[TestClass]
public sealed class HolonymNativeAttestationImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsHumanIdOptimismAttestationsAndRejectsAForeignIssuer()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "human-id/sign/optimism/schema-1";
        const string firstId = "onchain_evm_10_0x3248a";
        const string secondId = "onchain_evm_10_0x3248c";
        const string thirdId = "onchain_evm_10_0x3248d";
        var connection = new NativeConnection { ["attestationIds"] = thirdId + "," + firstId + "," + secondId };
        var reader = new HolonymNativeAttestationReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstId, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var rest = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 2, connection);
        Assert.IsFalse(rest.IsError, rest.Message);
        CollectionAssert.AreEqual(new[] { secondId, thirdId }, rest.Result.Records.Select(row => row.NativeKey).ToArray());
        Assert.IsNull(rest.Result.ContinuationToken);

        var projected = await reader.QueryNativeRecordsAsync(source, "HolonymNativeId", firstId,
            ["HolonymTransactionHash", "HolonymSchemaId", "HolonymRevoked"], 1, connection);
        Assert.IsFalse(projected.IsError, projected.Message);
        var row = projected.Result.Single();
        Assert.AreEqual(firstId, row.NativeKey);
        Assert.AreEqual("0xed916799d175795381ab32b243af5a2d872591b4198f8f9c3e5ac9fbf18bbe24",
            row.Fields["HolonymTransactionHash"]);
        Assert.AreEqual("onchain_evm_10_0x1", row.Fields["HolonymSchemaId"]);
        Assert.IsInstanceOfType<bool>(row.Fields["HolonymRevoked"]);
        Assert.IsFalse(row.Fields.ContainsKey("HolonymNativeId"));

        var foreignIssuer = new NativeConnection { ["attestationIds"] = "onchain_evm_10_0x1" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, null, 1, foreignIssuer)).IsError);
        var differentScope = new NativeConnection { ["attestationIds"] = firstId };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, differentScope)).IsError);
    }
}
