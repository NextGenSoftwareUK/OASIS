using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.PolkadotOASIS.IntegrationTests;

[TestClass]
public class SubstrateNativeExtrinsicTests
{
    [DataTestMethod]
    [DataRow("PolkadotOASIS", "https://rpc.polkadot.io/",
        "0x91b171bb158e2d3848fa23a9f1c25182fb8e20313b2c1eb49219da7a70ce90c3",
        "0xd21625ac0732fcaf92dad037b5cabb7bb02be42277fb7fb1d8aaad4fd918af52",
        "0x34af5a77ba32ff312fcdfe28cdb624bb386dacc6a7012fd59f5fba819e832a97", 34173541L, 55613L, 2)]
    [DataRow("BittensorOASIS", "https://archive.chain.opentensor.ai/",
        "0x2f0555cc76fc2840a25a6ea3b9637146806f1f44b090c175ffde2a7e5ab36c03",
        "0xd16be0b7002b79c8e88ca9dc915a09a908331ac64e8435d9af39ccef34e7da8f",
        "0x39b74ca4b456cc3b8fe5487da4b526635fe12c4338ea8b62581e57750ed41ad3", 9654773L, 1192L, 19)]
    [DataRow("ChainflipOASIS", "https://mainnet-rpc.chainflip.io/",
        "0x8b8c140b0af9db70686583e3f6bf2a59052bfe9584b97d20c45068281e976eb9",
        "0xd3cb4770b70d1e464a1c036b726519eb55fa98d4e41cc4f1f24ec4b8e6c2aee4",
        "0x98639e6d7856260fe6d2ea8f47324df8dca1b684f0ca916e1d3adcb667d42ae4", 15991646L, 227L, 249)]
    public async Task ImportsFinalizedScaleExtrinsicsAndProjectsNativeIdentity(
        string provider, string endpoint, string genesis, string hash, string root, long height, long secondSize, int count)
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "finalized-extrinsics";
        var connection = new NativeConnection
        {
            ["rpcUrl"] = endpoint, ["genesisHash"] = genesis,
            ["fromBlock"] = height.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["toBlock"] = height.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
        var reader = new SubstrateNativeExtrinsicReader(Enum.Parse<ProviderType>(provider));
        var discovered = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(discovered.IsError, discovered.Message);
        Assert.AreEqual(source, discovered.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(hash + ":0", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1000, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(count - 1, second.Result.Records.Count);
        Assert.AreEqual(hash + ":1", second.Result.Records.First().NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "extrinsicIndex", 1L,
            ["encodedSize", "blockNumber", "extrinsicsRoot", "scaleHex"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(hash + ":1", row.NativeKey);
        Assert.AreEqual(height, row.Fields["blockNumber"]);
        Assert.AreEqual(root, row.Fields["extrinsicsRoot"]);
        Assert.AreEqual(secondSize, row.Fields["encodedSize"]);
        Assert.AreEqual(secondSize * 2 + 2, ((string)row.Fields["scaleHex"]).LongCount());

        var wrong = new NativeConnection(connection) { ["genesisHash"] = "0x" + new string('0', 64) };
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(wrong)).ErrorCode);
    }
}
