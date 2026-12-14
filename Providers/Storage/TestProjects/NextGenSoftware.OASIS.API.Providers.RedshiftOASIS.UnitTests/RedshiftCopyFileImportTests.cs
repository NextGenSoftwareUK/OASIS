using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.RedshiftOASIS.UnitTests;

[TestClass]
public sealed class RedshiftCopyFileImportTests
{
    [TestMethod]
    [TestCategory("RequiresSetting")]
    public async Task ImportsAndProjectsTheOriginalTickitVenueCopyFile()
    {
        var fixture = Environment.GetEnvironmentVariable("OASIS_REDSHIFT_TICKIT_VENUE");
        Assert.IsFalse(string.IsNullOrWhiteSpace(fixture), "The workflow must supply the official TICKIT venue file.");
        const string table = "venue";
        var connection = new NativeConnection
        {
            ["table"] = table,
            ["keyColumn"] = "venueid",
            ["columns"] = """["venueid:smallint","venuename:text","venuecity:text","venuestate:text","venueseats:integer"]""",
            ["fileBase64"] = Convert.ToBase64String(await File.ReadAllBytesAsync(fixture!))
        };
        var provider = new RedshiftCopyFileReader();

        var sources = await provider.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(202L, sources.Result.Single(source => source.Name == table).EstimatedRecordCount);

        var first = await provider.ReadNativeRecordsAsync(table, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("1", first.Result.Records.Single().NativeKey);
        Assert.AreEqual("Toyota Park", first.Result.Records.Single().Fields["venuename"]);
        Assert.IsNotNull(first.Result.ContinuationToken);

        var second = await provider.ReadNativeRecordsAsync(table, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual("2", second.Result.Records.Single().NativeKey);
        Assert.AreEqual("Columbus", second.Result.Records.Single().Fields["venuecity"]);

        var projected = await provider.QueryNativeRecordsAsync(table, "venueid", 5L, ["venuename", "venueseats"], 1, connection);
        Assert.IsFalse(projected.IsError, projected.Message);
        var match = projected.Result.Single();
        Assert.AreEqual("5", match.NativeKey);
        Assert.AreEqual("Gillette Stadium", match.Fields["venuename"]);
        Assert.AreEqual(68756L, match.Fields["venueseats"]);
        Assert.AreEqual(2, match.Fields.Count);
    }
}
