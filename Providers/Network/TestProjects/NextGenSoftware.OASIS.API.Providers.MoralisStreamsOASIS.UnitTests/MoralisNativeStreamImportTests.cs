using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.MoralisStreamsOASIS.UnitTests;

[TestClass]
public sealed class MoralisNativeStreamImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsAndProjectsTwoApprovedEvmStreams()
    {
        var apiKey = Environment.GetEnvironmentVariable("MORALIS_API_KEY");
        var fixture = Environment.GetEnvironmentVariable("MORALIS_STREAMS_TRACK4_IDS");
        Assert.IsFalse(string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(fixture),
            "The protected Streams reader and two owned fixture IDs are required.");
        var ids = fixture!.ToLowerInvariant().Split(',', StringSplitOptions.TrimEntries);
        Assert.IsTrue(ids.Length == 2 && ids.Distinct(StringComparer.Ordinal).Count() == 2 &&
            ids.All(id => Guid.TryParseExact(id, "D", out _)), "Provide two distinct owned stream UUIDs.");
        Array.Sort(ids, StringComparer.Ordinal);

        var reader = new MoralisNativeStreamReader();
        var connection = new NativeConnection { ["apiKey"] = apiKey!, ["streamIds"] = $"{ids[1]},{ids[0]}" };
        const string source = "moralis-evm-streams";
        var listed = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(listed.IsError, listed.Message);
        Assert.AreEqual(source, listed.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(ids[0], first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);

        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        var stream = second.Result.Records.Single();
        Assert.AreEqual(ids[1], stream.NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);
        Assert.IsTrue((long)stream.Fields["MoralisStreamChainCount"] > 0L);
        Assert.IsFalse(stream.Fields.Keys.Any(key => key.Contains("Webhook", StringComparison.OrdinalIgnoreCase)));

        var projected = await reader.QueryNativeRecordsAsync(source, "MoralisStreamId", ids[1],
            ["MoralisStreamChainCount", "MoralisStreamTag"], 1, connection);
        Assert.IsFalse(projected.IsError, projected.Message);
        var match = projected.Result.Single();
        Assert.AreEqual(ids[1], match.NativeKey);
        Assert.AreEqual(stream.Fields["MoralisStreamChainCount"], match.Fields["MoralisStreamChainCount"]);
        Assert.AreEqual(stream.Fields["MoralisStreamTag"], match.Fields["MoralisStreamTag"]);
        Assert.AreEqual(2, match.Fields.Count);
    }
}
