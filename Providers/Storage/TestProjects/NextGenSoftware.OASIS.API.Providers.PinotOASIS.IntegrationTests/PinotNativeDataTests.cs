using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.PinotOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class PinotNativeDataTests
{
    [TestMethod]
    public async Task ImportsNativeTableRowsAndVirtuallyProjectsTypedColumns()
    {
        var endpoint = Environment.GetEnvironmentVariable("OASIS_TRACK4_PINOT");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var broker) && broker.IsLoopback,
            "A disposable Apache Pinot broker is required.");

        const string table = "track4_people";
        var reader = new PinotNativeDataReader();
        var connection = new NativeConnection { ["endpoint"] = endpoint!, ["table"] = table, ["keyColumn"] = "person_id" };
        var prior = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        try
        {
            var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(table, sources.Result.Single().Name);

            var first = await reader.ReadNativeRecordsAsync(table, null, 1, connection, deadline.Token);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual("ada", first.Result.Records.Single().NativeKey);
            Assert.AreEqual(36L, first.Result.Records.Single().Fields["age"]);
            Assert.IsNotNull(first.Result.ContinuationToken);

            var second = await reader.ReadNativeRecordsAsync(table, first.Result.ContinuationToken, 1, connection, deadline.Token);
            Assert.IsFalse(second.IsError, second.Message);
            Assert.AreEqual("alan", second.Result.Records.Single().NativeKey);
            Assert.IsNull(second.Result.ContinuationToken);

            var projection = await reader.QueryNativeRecordsAsync(table, "age", 41L, ["display_name"], 2, connection, deadline.Token);
            Assert.IsFalse(projection.IsError, projection.Message);
            Assert.AreEqual("alan", projection.Result.Single().NativeKey);
            Assert.AreEqual("Alan Turing", projection.Result.Single().Fields["display_name"]);

            var wrongKey = new NativeConnection(connection) { ["keyColumn"] = "unmapped" };
            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED",
                (await reader.ReadNativeRecordsAsync(table, null, 1, wrongKey, deadline.Token)).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = prior;
        }
    }
}
