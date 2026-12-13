using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.GitcoinPassportOASIS.UnitTests;

[TestClass]
public sealed class HumanPassportNativeScoreImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsOptimismScoreAttestationsAndRejectsTheStampsSchema()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "human-passport-optimism-scores";
        const string firstUid = "0x488a0474351598d82bceae355aac42a5442bc4b38bba6e4142b4edc92c64347c";
        const string secondUid = "0xc9d85c10f5778a057b3633b5b6759c4cb09277d6f20cd3b5bd0f1a6a98231691";
        var connection = new NativeConnection { ["attestationUids"] = secondUid + "," + firstUid };
        var reader = new HumanPassportNativeScoreReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstUid, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(secondUid, second.Result.Records.Single().NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "HumanPassportAttestationUid", firstUid,
            ["HumanPassportScoreRaw", "HumanPassportScoreDecimals", "HumanPassportScorerId"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var score = query.Result.Single();
        Assert.AreEqual(firstUid, score.NativeKey);
        Assert.AreEqual("12497000000000000000", score.Fields["HumanPassportScoreRaw"]);
        Assert.AreEqual(18, score.Fields["HumanPassportScoreDecimals"]);
        Assert.AreEqual(335L, score.Fields["HumanPassportScorerId"]);
        Assert.IsFalse(score.Fields.ContainsKey("HumanPassportAttestationUid"));

        var foreign = new NativeConnection { ["attestationUids"] = "0xf077aa5b157a512deb074a0e0f4b309037caf52f7136c2fa10dc48143c448909" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, null, 1, foreign)).IsError);
        var changed = new NativeConnection { ["attestationUids"] = firstUid };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}
