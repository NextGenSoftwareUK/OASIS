using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using Npgsql;

namespace NextGenSoftware.OASIS.API.Providers.RedshiftOASIS.IntegrationTests;

[TestClass]
public sealed class RedshiftManagedNativeImportTests
{
    [TestMethod]
    [TestCategory("RequiresSetting")]
    public async Task ImportsAndProjectsTheTickitVenueTableUsingTheManagedWarehouse()
    {
        var configured = Environment.GetEnvironmentVariable("REDSHIFT_CONN");
        Assert.IsFalse(string.IsNullOrWhiteSpace(configured), "The approved read-only REDSHIFT_CONN is required.");
        var database = new NpgsqlConnectionStringBuilder(configured!);
        const string table = "venue";
        var connection = new NativeConnection
        {
            ["host"] = database.Host!,
            ["port"] = database.Port.ToString(CultureInfo.InvariantCulture),
            ["database"] = database.Database!,
            ["username"] = database.Username!,
            ["password"] = database.Password!,
            ["schema"] = Environment.GetEnvironmentVariable("REDSHIFT_TRACK4_SCHEMA") ?? "public",
            ["table"] = table,
            ["keyColumn"] = "venueid"
        };
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var token = deadline.Token;
        var provider = new RedshiftNativeReader();
        var sources = await provider.ListNativeDataSourcesAsync(connection, token);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(table, sources.Result.Single().Name);

        var first = await provider.ReadNativeRecordsAsync(table, null, 1, connection, token);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("[1]", first.Result.Records.Single().NativeKey);
        Assert.AreEqual("Toyota Park", first.Result.Records.Single().Fields["venuename"]);
        Assert.IsNotNull(first.Result.ContinuationToken);

        var second = await provider.ReadNativeRecordsAsync(table, first.Result.ContinuationToken, 1, connection, token);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual("[2]", second.Result.Records.Single().NativeKey);
        Assert.AreEqual("Columbus", second.Result.Records.Single().Fields["venuecity"]);

        var projected = await provider.QueryNativeRecordsAsync(table, "venueid", (short)5, ["venuename", "venueseats"], 1, connection, token);
        Assert.IsFalse(projected.IsError, projected.Message);
        var match = projected.Result.Single();
        Assert.AreEqual("[5]", match.NativeKey);
        Assert.AreEqual("Gillette Stadium", match.Fields["venuename"]);
        Assert.AreEqual(68756, match.Fields["venueseats"]);
        Assert.AreEqual(2, match.Fields.Count);
    }
}
