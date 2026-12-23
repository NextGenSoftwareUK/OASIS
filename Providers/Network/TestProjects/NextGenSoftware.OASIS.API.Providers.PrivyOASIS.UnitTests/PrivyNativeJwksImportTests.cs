using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.PrivyOASIS.UnitTests;

[TestClass]
public sealed class PrivyNativeJwksImportTests
{
    [TestMethod]
    public async Task ImportsTheOfficialDemoVerificationKeysAndProjectsTheExactKey()
    {
        const string source = "privy-public-verification-keys";
        const string primaryDemo = "cm04asygd041fmry9zmcyn5o5";
        const string otherDemo = "clbqlwuao0001jw08c90nm06n";
        var reader = new PrivyNativeJwksReader();
        var settings = new NativeConnection { ["appId"] = primaryDemo };

        var sources = await reader.ListNativeDataSourcesAsync(settings);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, settings);
        Assert.IsFalse(first.IsError, first.Message);
        var key = first.Result.Records.Single();
        Assert.AreEqual(primaryDemo, key.Fields["PrivyAppId"]);
        Assert.AreEqual("sig", key.Fields["PrivyKeyUse"]);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var changed = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1,
            new NativeConnection { ["appId"] = otherDemo });
        Assert.IsTrue(changed.IsError, "A cursor from one Privy application must reject another application.");

        var remainder = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 100, settings);
        Assert.IsFalse(remainder.IsError, remainder.Message);
        Assert.IsTrue(remainder.Result.Records.Count >= 1);
        Assert.IsTrue(remainder.Result.Records.All(record => record.NativeKey != key.NativeKey));
        Assert.IsNull(remainder.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "PrivyVerificationKeyId", key.NativeKey,
            ["PrivyAppId", "PrivyAlgorithm", "PrivyKeyType", "PrivyCurve"], 1, settings);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var match = mapped.Result.Single();
        Assert.AreEqual(key.NativeKey, match.NativeKey);
        Assert.AreEqual(primaryDemo, match.Fields["PrivyAppId"]);
        Assert.AreEqual("ES256", match.Fields["PrivyAlgorithm"]);
        Assert.AreEqual("EC", match.Fields["PrivyKeyType"]);
        Assert.AreEqual("P-256", match.Fields["PrivyCurve"]);
        Assert.AreEqual(4, match.Fields.Count);
    }
}
