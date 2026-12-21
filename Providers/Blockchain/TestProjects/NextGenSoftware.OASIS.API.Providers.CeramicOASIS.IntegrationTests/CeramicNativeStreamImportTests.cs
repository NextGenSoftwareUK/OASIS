using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.CeramicOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class CeramicNativeStreamImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsSelectedSignedStreamRecordsAfterTheBridgeRestarts()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var endpoint = Environment.GetEnvironmentVariable("OASIS_TRACK4_CERAMIC_URL");
        var token = Environment.GetEnvironmentVariable("OASIS_CERAMIC_STORAGE_TOKEN");
        var stream = Environment.GetEnvironmentVariable("OASIS_TRACK4_CERAMIC_STREAM");
        Assert.IsFalse(string.IsNullOrWhiteSpace(endpoint));
        Assert.IsFalse(string.IsNullOrWhiteSpace(token));
        Assert.IsFalse(string.IsNullOrWhiteSpace(stream));
        var original = NativeConnectionGuard.AllowPrivateOverride;
        try
        {
            NativeConnectionGuard.AllowPrivateOverride = true;
            var connection = new NativeConnection
            {
                ["serviceUrl"] = endpoint!,
                ["serviceToken"] = token!,
                ["streamId"] = stream!,
                ["keys"] = JsonSerializer.Serialize(new[] { "stream/b", "stream/a" })
            };
            var reader = new CeramicNativeStreamReader();
            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(stream, sources.Result.Single().Name);

            var first = await reader.ReadNativeRecordsAsync(stream!, null, 1, connection);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual("stream/a", first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(stream!, first.Result.ContinuationToken, 1, connection);
            Assert.IsFalse(second.IsError, second.Message);
            Assert.AreEqual("stream/b", second.Result.Records.Single().NativeKey);
            Assert.IsNull(second.Result.ContinuationToken);

            var found = await reader.QueryNativeRecordsAsync(stream!, "CeramicKey", "stream/b",
                ["CeramicValue", "CeramicStreamId"], 1, connection);
            Assert.IsFalse(found.IsError, found.Message);
            var row = found.Result.Single();
            Assert.AreEqual("ceramic ☄", row.Fields["CeramicValue"]);
            Assert.AreEqual(stream, row.Fields["CeramicStreamId"]);
            Assert.IsFalse(row.Fields.ContainsKey("CeramicKey"));

            var missing = new NativeConnection(connection) { ["keys"] = JsonSerializer.Serialize(new[] { "stream/missing" }) };
            Assert.IsTrue((await reader.ReadNativeRecordsAsync(stream!, null, 1, missing)).IsError);
            Assert.IsTrue((await reader.ReadNativeRecordsAsync(stream!, first.Result.ContinuationToken, 1, missing)).IsError);
            var differentStream = new NativeConnection(connection) { ["streamId"] = stream + "a" };
            Assert.IsTrue((await reader.ListNativeDataSourcesAsync(differentStream)).IsError);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = original;
        }
    }
}
