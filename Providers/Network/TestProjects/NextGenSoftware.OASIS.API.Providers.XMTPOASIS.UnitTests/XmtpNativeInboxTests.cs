using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.XMTPOASIS.UnitTests;

[TestClass]
public sealed class XmtpNativeInboxTests
{
    [TestMethod]
    [TestCategory("RequiresSetting")]
    public async Task ImportsRealIdentityAssociationsAndProjectsInboxIds()
    {
        const string source = "xmtp-inbox-identities";
        var fixture = Environment.GetEnvironmentVariable("XMTP_TRACK4_FIXTURE")
            ?? throw new InvalidOperationException("The disposable XMTP fixture is required.");
        var expected = JsonSerializer.Deserialize<Dictionary<string, string>>(await File.ReadAllTextAsync(fixture))
            ?? throw new InvalidDataException("The disposable fixture must contain native inbox identities.");
        Assert.AreEqual(2, expected.Count);
        var keys = expected.Keys.OrderBy(key => key, StringComparer.Ordinal).ToArray();
        var connection = new NativeConnection
        {
            ["backendUrl"] = "http://127.0.0.1:5050",
            ["addresses"] = string.Join(",", keys.Reverse())
        };
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new XmtpNativeInboxReader();
            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(source, sources.Result.Single().Name);

            var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual(keys[0], first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);

            var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
            Assert.IsFalse(next.IsError, next.Message);
            Assert.AreEqual(keys[1], next.Result.Records.Single().NativeKey);
            Assert.IsNull(next.Result.ContinuationToken);

            var query = await reader.QueryNativeRecordsAsync(source, "XmtpAddress", keys[1],
                ["XmtpInboxId"], 1, connection);
            Assert.IsFalse(query.IsError, query.Message);
            var row = query.Result.Single();
            Assert.AreEqual(keys[1], row.NativeKey);
            Assert.AreEqual(expected[keys[1]], row.Fields["XmtpInboxId"]);
            Assert.IsFalse(row.Fields.ContainsKey("XmtpAddress"));

            var changed = new NativeConnection(connection) { ["addresses"] = keys[1] };
            Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }
}
