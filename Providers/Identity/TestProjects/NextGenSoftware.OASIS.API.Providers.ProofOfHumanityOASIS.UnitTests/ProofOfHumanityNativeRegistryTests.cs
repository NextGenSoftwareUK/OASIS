using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ProofOfHumanityOASIS.UnitTests;

[TestClass]
public sealed class ProofOfHumanityNativeRegistryTests
{
    [TestMethod]
    public async Task ImportsFinalizedAddressesAndProjectsTypedRegistryFields()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string first = "0xab5801a7d398351b8be11c439e05c5b3259aec9b";
        const string second = "0xd8da6bf26964af9d7eed9e03e53415d37aa96045";
        using var oracle = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        var heights = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var deployment in ProofOfHumanityOASIS.MainnetDeployments)
        {
            using var response = await oracle.PostAsJsonAsync(deployment.RpcUrl, new
            {
                jsonrpc = "2.0", id = 1, method = "eth_getBlockByNumber", @params = new object[] { "finalized", false }
            });
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
            var number = json.RootElement.GetProperty("result").GetProperty("number").GetString()!;
            heights[deployment.Chain] = Convert.ToInt64(number[2..], 16);
        }

        var connection = new NativeConnection
        {
            ["addresses"] = second + "," + first,
            ["ethereumBlock"] = heights["ethereum"].ToString(CultureInfo.InvariantCulture),
            ["gnosisBlock"] = heights["gnosis"].ToString(CultureInfo.InvariantCulture)
        };
        const string source = "registry-observations";
        var reader = new ProofOfHumanityNativeRegistryReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var page = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(page.IsError, page.Message);
        Assert.AreEqual("ethereum:" + first, page.Result.Records.Single().NativeKey);
        Assert.IsNotNull(page.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, page.Result.ContinuationToken, 5, connection);
        Assert.IsFalse(next.IsError, next.Message);
        CollectionAssert.AreEqual(new[] { "ethereum:" + second, "gnosis:" + first, "gnosis:" + second },
            next.Result.Records.Select(record => record.NativeKey).ToArray());
        Assert.IsNull(next.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "chain", "gnosis", ["isHuman", "blockNumber"], 8, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        Assert.AreEqual(2, mapped.Result.Count);
        foreach (var record in mapped.Result)
        {
            Assert.IsTrue(record.Fields["isHuman"] is bool);
            Assert.AreEqual(heights["gnosis"], record.Fields["blockNumber"]);
            Assert.IsFalse(record.Fields.ContainsKey("blockHash"));
        }
        var changed = new NativeConnection(connection) { ["addresses"] = second };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, page.Result.ContinuationToken, 1, changed)).IsError);
    }
}
