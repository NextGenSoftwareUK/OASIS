using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ReservoirOASIS.UnitTests;

[TestClass]
public sealed class ReservoirNativeTokenTests
{
    [TestMethod]
    [TestCategory("RequiresSetting")]
    public async Task ImportsNativeIndexedTokensAndProjectsContractFields()
    {
        const string source = "reservoir-indexed-tokens";
        var fixture = Environment.GetEnvironmentVariable("RESERVOIR_TRACK4_FIXTURE")
            ?? throw new InvalidOperationException("The disposable Reservoir fixture is required.");
        using var expected = JsonDocument.Parse(await File.ReadAllTextAsync(fixture));
        var contract = expected.RootElement.GetProperty("contract").GetString()
            ?? throw new InvalidDataException("The native Reservoir fixture is missing its contract.");
        var ids = expected.RootElement.GetProperty("tokenIds").EnumerateArray()
            .Select(value => value.GetString()).ToArray();
        CollectionAssert.AreEqual(new[] { "91", "92", "93" }, ids);
        var connection = new NativeConnection
        {
            ["endpoint"] = "http://127.0.0.1:3084",
            ["contract"] = contract,
            ["tokenIds"] = "93,91,92"
        };
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new ReservoirNativeTokenReader();
            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(source, sources.Result.Single().Name);

            var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual(contract + ":91", first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);

            var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 2, connection);
            Assert.IsFalse(next.IsError, next.Message);
            CollectionAssert.AreEqual(new[] { contract + ":92", contract + ":93" },
                next.Result.Records.Select(row => row.NativeKey).ToArray());
            Assert.IsNull(next.Result.ContinuationToken);

            var query = await reader.QueryNativeRecordsAsync(source, "ReservoirTokenId", "92",
                ["ReservoirTokenContract", "ReservoirTokenKind"], 1, connection);
            Assert.IsFalse(query.IsError, query.Message);
            var row = query.Result.Single();
            Assert.AreEqual(contract + ":92", row.NativeKey);
            Assert.AreEqual(contract, row.Fields["ReservoirTokenContract"]);
            Assert.AreEqual("erc721", row.Fields["ReservoirTokenKind"]);
            Assert.IsFalse(row.Fields.ContainsKey("ReservoirTokenId"));

            var changed = new NativeConnection(connection) { ["tokenIds"] = "92" };
            Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }
}
