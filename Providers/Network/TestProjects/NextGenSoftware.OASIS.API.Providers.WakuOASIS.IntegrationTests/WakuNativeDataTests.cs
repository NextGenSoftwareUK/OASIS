#nullable enable
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.WakuOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class WakuNativeDataTests
{
    [TestMethod]
    public async Task ImportsHashVerifiedMessagesAndVirtuallyProjectsTheirOriginalPayload()
    {
        string Require(string variable) => Environment.GetEnvironmentVariable(variable)
            ?? throw new InvalidOperationException("Missing Waku fixture setting " + variable);
        var endpoint = Require("OASIS_TRACK4_WAKU_ORIGIN");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var fixture)
            && fixture.IsLoopback && fixture.Scheme == "http", "The disposable Waku Store fixture is required.");
        var source = Require("OASIS_TRACK4_WAKU_TOPIC");
        var records = JsonSerializer.Deserialize<Dictionary<string, string>>(Require("OASIS_TRACK4_WAKU_MESSAGES"))!;
        var sorted = records.Keys.Order(StringComparer.Ordinal).ToArray();
        Assert.AreEqual(2, sorted.Length);
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            var reader = new WakuNativeDataReader();
            var connection = new NativeConnection
            {
                ["endpoint"] = endpoint,
                ["pubsubTopic"] = Require("OASIS_TRACK4_WAKU_PUBSUB"),
                ["contentTopic"] = source,
                ["hashes"] = string.Join(',', sorted.Reverse())
            };
            var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(source, sources.Result.Single().Name);
            var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection, deadline.Token);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual(sorted[0], first.Result.Records.Single().NativeKey);
            Assert.AreEqual(records[sorted[0]], first.Result.Records.Single().Fields["payloadBase64"]);
            var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection, deadline.Token);
            Assert.IsFalse(next.IsError, next.Message);
            Assert.AreEqual(sorted[1], next.Result.Records.Single().NativeKey);
            Assert.IsNull(next.Result.ContinuationToken);

            var query = await reader.QueryNativeRecordsAsync(source, "messageHash", sorted[1], ["payloadBase64"], 1, connection, deadline.Token);
            Assert.IsFalse(query.IsError, query.Message);
            Assert.AreEqual(sorted[1], query.Result.Single().NativeKey);
            Assert.AreEqual(records[sorted[1]], query.Result.Single().Fields["payloadBase64"]);
            var wrongTopic = await reader.ListNativeDataSourcesAsync(
                new NativeConnection(connection) { ["contentTopic"] = "/other/1/topic/proto" }, deadline.Token);
            Assert.IsTrue(wrongTopic.IsError, "The message hash must also match the requested application topics.");
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }
}
