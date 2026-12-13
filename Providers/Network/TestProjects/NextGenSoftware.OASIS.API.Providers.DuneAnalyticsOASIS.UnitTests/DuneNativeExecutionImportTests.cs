using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.DuneAnalyticsOASIS.UnitTests;

[TestClass]
public sealed class DuneNativeExecutionImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsCompletedEthereumBlockRowsAndProjectsTypedFields()
    {
        var apiKey = Environment.GetEnvironmentVariable("DUNE_API_KEY");
        var executionId = Environment.GetEnvironmentVariable("DUNE_TRACK4_EXECUTION_ID");
        Assert.IsFalse(string.IsNullOrWhiteSpace(apiKey), "Provision the protected DUNE_API_KEY fixture.");
        Assert.IsFalse(string.IsNullOrWhiteSpace(executionId), "Provide the completed DUNE_TRACK4_EXECUTION_ID fixture.");
        var connection = new NativeConnection { ["apiKey"] = apiKey, ["executionId"] = executionId };
        var reader = new DuneNativeExecutionReader();
        const string source = "dune-execution-rows";
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(executionId + ":0", first.Result.Records.Single().NativeKey);
        Assert.AreEqual(19694600L, first.Result.Records.Single().Fields["block_number"]);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(executionId + ":1", second.Result.Records.Single().NativeKey);
        Assert.AreEqual(24031164L, second.Result.Records.Single().Fields["block_number"]);
        Assert.IsNull(second.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "block_number", 24031164L, ["block_hash"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var record = mapped.Result.Single();
        Assert.AreEqual(executionId + ":1", record.NativeKey);
        Assert.AreEqual("0xe52523d65054dcb0285fee8409e42de0dd8a237dce8689d2778ef3d84c309156", record.Fields["block_hash"]);
        Assert.IsFalse(record.Fields.ContainsKey("block_number"));

        connection["executionId"] = "01HKZJ2683PHF9Q9PHHQ8FW4Q1";
        var wrong = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsTrue(wrong.IsError, "A cursor from another execution must be rejected before reading.");
    }
}
