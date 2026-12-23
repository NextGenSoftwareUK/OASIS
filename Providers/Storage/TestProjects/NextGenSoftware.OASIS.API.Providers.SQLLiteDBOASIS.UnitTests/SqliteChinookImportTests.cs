using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.UnitTests;

[TestClass]
public sealed class SqliteChinookImportTests
{
    [TestMethod]
    public async Task ImportsAndProjectsTheUnmodifiedChinookSQLiteDatabase()
    {
        var path = Environment.GetEnvironmentVariable("OASIS_SQLITE_CHINOOK_FILE");
        Assert.IsFalse(string.IsNullOrWhiteSpace(path), "The qualification workflow must supply the pinned Chinook database.");
        var bytes = await File.ReadAllBytesAsync(path!);
        var reader = new SQLLiteDBOASIS("Data Source=:memory:")
        {
            NativeImportConnectionString = new SqliteConnectionStringBuilder { DataSource = path! }.ConnectionString
        };
        var settings = new NativeConnection
        {
            ["fileName"] = "Chinook.sqlite",
            ["fileBase64"] = Convert.ToBase64String(bytes)
        };
        const string source = "Album";

        var tables = await reader.ListNativeDataSourcesAsync(settings);
        Assert.IsFalse(tables.IsError, tables.Message);
        Assert.AreEqual(347L, tables.Result.Single(table => table.Name == source).EstimatedRecordCount);

        var first = await reader.ReadNativeRecordsAsync(source, null!, 1, settings);
        Assert.IsFalse(first.IsError, first.Message);
        var row = first.Result.Records.Single();
        Assert.AreEqual("[1]", row.NativeKey);
        Assert.AreEqual("For Those About To Rock We Salute You", row.Fields["Title"]);
        Assert.IsNotNull(first.Result.ContinuationToken);

        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, settings);
        Assert.IsFalse(second.IsError, second.Message);
        var secondRow = second.Result.Records.Single();
        Assert.AreEqual("[2]", secondRow.NativeKey);
        Assert.AreEqual(2L, secondRow.Fields["AlbumId"]);

        var projected = await reader.QueryNativeRecordsAsync(source, "AlbumId", 2L, ["Title", "ArtistId"], 1);
        Assert.IsFalse(projected.IsError, projected.Message);
        var match = projected.Result.Single();
        Assert.AreEqual(secondRow.NativeKey, match.NativeKey);
        Assert.AreEqual("Balls to the Wall", match.Fields["Title"]);
        Assert.AreEqual(2L, match.Fields["ArtistId"]);
        Assert.AreEqual(2, match.Fields.Count);
    }
}
