using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NATS.Client.Core;
using NATS.Client.JetStream.Models;
using NATS.Net;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.NATSJetStreamOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public class NatsNativeDataTests
{
    [TestMethod]
    public async Task ReadsAndQueriesAnApplicationStreamWithoutConsumersOrSourceWrites()
    {
        if (Environment.GetEnvironmentVariable("OASIS_NATS_CQL_STATE") is null)
            throw new InvalidOperationException("The disposable CI JetStream engine is required.");

        const string url = "nats://127.0.0.1:14222";
        var streamName = "TEST_NATIVE_" + Guid.NewGuid().ToString("N");
        var subjects = streamName + ".>";
        await using var client = new NatsConnection(NatsOpts.Default with { Url = url });
        var jetStream = client.CreateJetStreamContext();
        await jetStream.CreateStreamAsync(new StreamConfig(streamName, new[] { subjects }));
        var savedGuard = NativeConnectionGuard.AllowPrivateOverride;
        try
        {
            var first = await jetStream.PublishAsync(streamName + ".created", Encoding.UTF8.GetBytes("first"));
            Assert.IsNull(first.Error);
            var second = await jetStream.PublishAsync(streamName + ".changed", Encoding.UTF8.GetBytes("second"));
            Assert.IsNull(second.Error);
            var third = await jetStream.PublishAsync(streamName + ".changed", Encoding.UTF8.GetBytes("third"));
            Assert.IsNull(third.Error);

            NativeConnectionGuard.AllowPrivateOverride = true;
            var connection = new NativeConnection { ["url"] = url };
            INativeDataQueryProvider reader = new NATSJetStreamOASIS();

            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(3L, sources.Result.Single(source => source.Name == streamName).EstimatedRecordCount);

            var page = await reader.ReadNativeRecordsAsync(streamName, null, 1, connection);
            Assert.IsFalse(page.IsError, page.Message);
            Assert.AreEqual("1", page.Result.Records.Single().Fields["sequence"]);
            Assert.IsNotNull(page.Result.ContinuationToken);
            var rest = await reader.ReadNativeRecordsAsync(streamName, page.Result.ContinuationToken, 2, connection);
            Assert.IsFalse(rest.IsError, rest.Message);
            Assert.AreEqual(2, rest.Result.Records.Count);

            var query = await reader.QueryNativeRecordsAsync(streamName, "subject", streamName + ".changed",
                new[] { "payloadBase64" }, 1, connection);
            Assert.IsFalse(query.IsError, query.Message);
            var match = query.Result.Single();
            Assert.AreEqual(rest.Result.Records[0].NativeKey, match.NativeKey);
            Assert.AreEqual(Convert.ToBase64String(Encoding.UTF8.GetBytes("second")), match.Fields.Single().Value);

            var unchanged = await jetStream.GetStreamAsync(streamName);
            Assert.AreEqual(3L, Convert.ToInt64(unchanged.Info.State.Messages));
            Assert.AreEqual(0, Convert.ToInt32(unchanged.Info.State.ConsumerCount));
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = savedGuard;
            Assert.IsTrue(await jetStream.DeleteStreamAsync(streamName));
        }
    }
}
