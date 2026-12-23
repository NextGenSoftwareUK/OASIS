using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.EspressoSystemsOASIS.UnitTests;

[TestClass]
public sealed class EspressoNativeHeaderImportTests
{
    [TestMethod]
    public async Task ImportsExactEspressoHeadersAndProjectsReportedFinality()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "espresso-mainnet-headers";
        var connection = new NativeConnection { ["heights"] = "2,1" };
        var reader = new EspressoNativeBlockHeaderReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("1", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual("2", next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "EspressoBlockHeight", "1", ["EspressoReportedFinalizedL1Hash", "EspressoTimestampUnix"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var header = query.Result.Single();
        Assert.AreEqual("1", header.NativeKey);
        Assert.AreEqual("0x635350c09bb6827bdca8c4ff5a666fa055a4c712aa2c099517ed26e3531fcfa8", header.Fields["EspressoReportedFinalizedL1Hash"]);
        Assert.IsTrue((long)header.Fields["EspressoTimestampUnix"] > 0);
        Assert.IsFalse(header.Fields.ContainsKey("EspressoBlockHeight"));

        var changed = new NativeConnection(connection) { ["heights"] = "1" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}
