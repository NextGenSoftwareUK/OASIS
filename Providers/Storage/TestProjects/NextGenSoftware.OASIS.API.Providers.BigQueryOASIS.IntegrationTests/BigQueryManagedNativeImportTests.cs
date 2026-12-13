using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.BigQueryOASIS.IntegrationTests;

[TestClass]
public sealed class BigQueryManagedNativeImportTests
{
    [TestMethod]
    [TestCategory("RequiresSetting")]
    public async Task ImportsAndProjectsGoogleShakespeareTableUsingOnlyTabledataReads()
    {
        var serviceAccount = Environment.GetEnvironmentVariable("BIGQUERY_CI_SERVICE_ACCOUNT_JSON");
        Assert.IsFalse(string.IsNullOrWhiteSpace(serviceAccount), "The approved BigQuery CI service account is required.");
        const string table = "shakespeare";
        var connection = new NativeConnection
        {
            ["projectId"] = "bigquery-public-data",
            ["dataset"] = "samples",
            ["tables"] = table,
            ["keyColumns"] = "word,corpus",
            ["serviceAccountJson"] = serviceAccount!
        };
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var token = deadline.Token;
        INativeDataQueryProvider reader = new BigQueryOASIS("reader");
        Assert.AreEqual("bigquery://bigquery-public-data/samples", reader.DescribeVirtualQueryConnection(connection));

        var nativeSources = await reader.ListNativeDataSourcesAsync(connection, token);
        Assert.IsFalse(nativeSources.IsError, nativeSources.Message);
        Assert.AreEqual(table, nativeSources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(table, null!, 1, connection, token);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var original = first.Result.Records.Single();
        Assert.IsTrue(original.Fields["word"] is string { Length: > 0 });
        Assert.IsTrue(original.Fields["corpus"] is string { Length: > 0 });
        Assert.IsTrue(original.Fields["word_count"] is long count && count > 0);

        var next = await reader.ReadNativeRecordsAsync(table, first.Result.ContinuationToken, 1, connection, token);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreNotEqual(original.NativeKey, next.Result.Records.Single().NativeKey);

        var matches = new KeyValuePair<string, object>[]
        {
            new("word", original.Fields["word"]),
            new("corpus", original.Fields["corpus"])
        };
        var projected = await reader.QueryNativeRecordsAsync(table, matches, ["word_count"], 1, connection, token);
        Assert.IsFalse(projected.IsError, projected.Message);
        var exact = projected.Result.Single();
        Assert.AreEqual(original.NativeKey, exact.NativeKey);
        Assert.AreEqual(original.Fields["word_count"], exact.Fields["word_count"]);
        Assert.AreEqual(1, exact.Fields.Count);
    }
}
