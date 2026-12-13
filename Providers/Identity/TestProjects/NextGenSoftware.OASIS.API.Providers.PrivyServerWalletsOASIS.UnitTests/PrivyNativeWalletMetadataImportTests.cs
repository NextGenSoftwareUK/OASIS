using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.PrivyServerWalletsOASIS.UnitTests;

[TestClass]
public sealed class PrivyNativeWalletMetadataImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsAndProjectsThreeApprovedPrivyWallets()
    {
        var appId = Environment.GetEnvironmentVariable("PRIVY_TEST_APP_ID");
        var secret = Environment.GetEnvironmentVariable("PRIVY_TRACK4_READ_ONLY_APP_SECRET");
        var fixture = Environment.GetEnvironmentVariable("PRIVY_WALLET_TRACK4_IDS");
        Assert.IsFalse(string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(fixture),
            "Supply the test app, its read-only credential and three owned wallet IDs.");
        var ids = fixture!.Split(',', StringSplitOptions.TrimEntries);
        Assert.IsTrue(ids.Length == 3 && ids.Distinct(StringComparer.Ordinal).Count() == 3 && ids.All(id => id.Length > 0),
            "Use three distinct owned Privy wallet IDs.");
        Array.Sort(ids, StringComparer.Ordinal);

        const string source = "privy-app-wallet-metadata";
        var reader = new PrivyNativeWalletMetadataReader();
        var connection = new NativeConnection { ["appId"] = appId!, ["appSecret"] = secret!, ["walletIds"] = fixture };
        var listed = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(listed.IsError, listed.Message);
        Assert.AreEqual(source, listed.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(ids[0], first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);

        var remainder = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 2, connection);
        Assert.IsFalse(remainder.IsError, remainder.Message);
        CollectionAssert.AreEqual(ids[1..], remainder.Result.Records.Select(record => record.NativeKey).ToArray());
        Assert.IsNull(remainder.Result.ContinuationToken);
        var target = remainder.Result.Records.Last();
        Assert.AreEqual(DateTimeKind.Utc, ((DateTime)target.Fields["PrivyWalletCreatedUtc"]).Kind);
        Assert.IsTrue(target.Fields["PrivyWalletAddress"] is string { Length: > 0 });

        var projected = await reader.QueryNativeRecordsAsync(source, "PrivyWalletId", ids[2],
            ["PrivyWalletAddress", "PrivyWalletCreatedUtc"], 1, connection);
        Assert.IsFalse(projected.IsError, projected.Message);
        var mapped = projected.Result.Single();
        Assert.AreEqual(ids[2], mapped.NativeKey);
        Assert.AreEqual(target.Fields["PrivyWalletAddress"], mapped.Fields["PrivyWalletAddress"]);
        Assert.AreEqual(target.Fields["PrivyWalletCreatedUtc"], mapped.Fields["PrivyWalletCreatedUtc"]);
        Assert.AreEqual(2, mapped.Fields.Count);
    }
}
