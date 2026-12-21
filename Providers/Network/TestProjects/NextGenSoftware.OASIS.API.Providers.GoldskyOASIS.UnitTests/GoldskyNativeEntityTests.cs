using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.GoldskyOASIS.UnitTests;

[TestClass]
public sealed class GoldskyNativeEntityTests
{
    [TestMethod]
    public async Task ImportsPublicDelphiEntitiesAndProjectsExactNativeFields()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string firstId = "0x000fc0d0836e5ba196f6068daa29b5b3cc7aae74d9611e854a3cfb13a602d756-1";
        const string secondId = "0x0013012bf5f4b0e1250dc95aa7b16aed21af8dc2bcda458aac2ae5cd782f1126-0";
        const string source = "entities";
        var connection = new NativeConnection
        {
            ["endpoint"] = "https://api.goldsky.com/api/public/project_cmnoqdag1obop01z3efnu8ssq/subgraphs/delphi-mainnet-autoset/1.0.0/gn",
            ["entity"] = "gatewayBuy",
            ["fields"] = "buyer,block_number,transactionHash_",
            ["entityIds"] = secondId + "," + firstId
        };
        var reader = new GoldskyNativeEntityReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstId, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual(secondId, next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "id", secondId, ["buyer", "transactionHash_"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var entity = mapped.Result.Single();
        Assert.AreEqual(secondId, entity.NativeKey);
        Assert.AreEqual(secondId.Split('-')[0], entity.Fields["transactionHash_"]);
        Assert.IsTrue(entity.Fields["buyer"] is string address && address.Length == 42);
        Assert.IsFalse(entity.Fields.ContainsKey("block_number"));

        var changed = new NativeConnection(connection) { ["fields"] = "buyer" };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed);
        Assert.IsTrue(invalidCursor.IsError);
    }
}
