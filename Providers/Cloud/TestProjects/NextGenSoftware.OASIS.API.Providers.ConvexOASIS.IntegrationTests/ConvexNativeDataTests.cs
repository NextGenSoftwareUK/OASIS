using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.ConvexOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class ConvexNativeDataTests
{
    [TestMethod]
    public async Task ImportsExactSnapshotPagesAndVirtuallyProjectsTypedRows()
    {
        var endpoint = Environment.GetEnvironmentVariable("OASIS_TRACK4_CONVEX");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var origin) && origin.IsLoopback,
            "An isolated self-hosted Convex backend is required.");
        var key = Environment.GetEnvironmentVariable("OASIS_TRACK4_CONVEX_KEY");
        Assert.IsFalse(string.IsNullOrWhiteSpace(key));

        const string table = "track4_people";
        var connection = new NativeConnection { ["endpoint"] = endpoint!, ["tableName"] = table, ["deployKey"] = key! };
        var prior = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        try
        {
            var reader = new ConvexNativeDataReader();
            var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(table, sources.Result.Single().Name);

            var first = await reader.ReadNativeRecordsAsync(table, null, 1, connection, deadline.Token);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(table, first.Result.ContinuationToken, 1, connection, deadline.Token);
            Assert.IsFalse(second.IsError, second.Message);
            Assert.IsNull(second.Result.ContinuationToken);
            var documents = first.Result.Records.Concat(second.Result.Records).ToArray();
            Assert.AreEqual(2, documents.Select(row => row.NativeKey).Distinct().Count());
            CollectionAssert.AreEquivalent(new[] { "Ada", "Alan" }, documents.Select(row => row.Fields["name"]).ToArray());
            Assert.IsTrue(documents.All(row => row.NativeKey == (string)row.Fields["_id"]));

            var projection = await reader.QueryNativeRecordsAsync(table, "age", 41L, ["name"], 1, connection, deadline.Token);
            Assert.IsFalse(projection.IsError, projection.Message);
            Assert.AreEqual("Alan", projection.Result.Single().Fields["name"]);

            const string otherTable = "track4_other";
            var other = new NativeConnection(connection) { ["tableName"] = otherTable };
            var refused = await reader.ReadNativeRecordsAsync(otherTable, first.Result.ContinuationToken, 1, other, deadline.Token);
            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", refused.ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = prior;
        }
    }
}
