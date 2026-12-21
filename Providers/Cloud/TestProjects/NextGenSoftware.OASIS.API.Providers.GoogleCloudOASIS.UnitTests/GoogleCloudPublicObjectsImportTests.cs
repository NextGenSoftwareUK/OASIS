using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.GoogleCloudOASIS.UnitTests;

[TestClass]
public sealed class GoogleCloudPublicObjectsImportTests
{
    [TestMethod]
    public async Task ImportsAndProjectsExactPublisherSampleMetadata()
    {
        const string bucket = "cloud-samples-data";
        const string firstName = "bigquery/us-states/us-states-by-date.csv";
        const string secondName = "bigquery/us-states/us-states.csv";
        var reader = new GoogleCloudOASIS("reader", "reader", enableStorage: false, enableFirestore: false,
            enableBigQuery: false);
        var settings = new NativeConnection
        {
            ["publicBucket"] = bucket,
            ["publicObjectNames"] = $"[\"{secondName}\",\"{firstName}\"]"
        };
        Assert.AreEqual("gcs://storage.googleapis.com", reader.DescribeNativeConnection(settings));

        var sources = await reader.ListNativeDataSourcesAsync(settings);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(bucket, sources.Result.Single().Name);
        Assert.AreEqual(2L, sources.Result.Single().EstimatedRecordCount);
        var first = await reader.ReadNativeRecordsAsync(bucket, null!, 1, settings);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstName, first.Result.Records.Single().NativeKey);
        Assert.AreEqual(1243L, first.Result.Records.Single().Fields["size"]);
        Assert.IsNotNull(first.Result.ContinuationToken);

        var second = await reader.ReadNativeRecordsAsync(bucket, first.Result.ContinuationToken, 1, settings);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(secondName, second.Result.Records.Single().NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);
        var mapped = await reader.QueryNativeRecordsAsync(bucket, "size", 688L,
            ["generation", "updatedUtc", "contentType"], 1, settings);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var record = mapped.Result.Single();
        Assert.AreEqual(secondName, record.NativeKey);
        Assert.AreEqual("1520271655416517", record.Fields["generation"]);
        Assert.AreEqual(new DateTime(2018, 3, 5, 17, 40, 55, 413, DateTimeKind.Utc), record.Fields["updatedUtc"]);
        Assert.AreEqual("application/octet-stream", record.Fields["contentType"]);
        Assert.AreEqual(3, record.Fields.Count);

        settings["publicObjectNames"] = $"[\"{firstName}\"]";
        var differentSelection = await reader.ReadNativeRecordsAsync(bucket, first.Result.ContinuationToken, 1, settings);
        Assert.IsTrue(differentSelection.IsError, "An existing cursor must reject a different public object selection.");
    }
}
