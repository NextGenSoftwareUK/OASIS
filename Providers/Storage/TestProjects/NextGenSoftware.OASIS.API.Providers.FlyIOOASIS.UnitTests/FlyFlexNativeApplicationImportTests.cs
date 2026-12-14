using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.FlyIOOASIS.UnitTests;

[TestClass]
[DoNotParallelize]
public sealed class FlyFlexNativeApplicationImportTests
{
    [TestMethod, TestCategory("NativeEngineFixture")]
    public async Task ReadsAndProjectsFlyFlexRowsThroughVerifyFullWithARestrictedRole()
    {
        const string source = "fly_track4_records";
        Assert.AreEqual("1", Environment.GetEnvironmentVariable("OASIS_FLY_TRACK4_IMPORT"),
            "Run against the owned Fly Postgres Flex fixture supplied by CI.");
        var port = Environment.GetEnvironmentVariable("OASIS_FLY_TRACK4_PORT");
        Assert.IsTrue(int.TryParse(port, out var number) && number is > 1023 and <= 65535);
        var password = Environment.GetEnvironmentVariable("OASIS_FLY_TRACK4_PASSWORD");
        Assert.IsFalse(string.IsNullOrEmpty(password));

        INativeDataQueryProvider reader = new FlyIOOASIS("Host=reader.invalid");
        Assert.AreEqual(ProviderType.FlyIOOASIS, reader.NativeDataProviderType);
        var settings = new NativeConnection
        {
            ["host"] = "127.0.0.1", ["port"] = port!, ["database"] = "oasis_fly",
            ["username"] = "oasis_reader", ["password"] = password!, ["sslMode"] = "verify-full",
            ["tables"] = source
        };
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var available = await reader.ListNativeDataSourcesAsync(settings);
            Assert.IsFalse(available.IsError, available.Message);
            Assert.AreEqual(source, available.Result.Single().Name);

            var first = await reader.ReadNativeRecordsAsync(source, null, 1, settings);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual("[\"1\"]", first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var rest = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 5, settings);
            Assert.IsFalse(rest.IsError, rest.Message);
            Assert.AreEqual(3, rest.Result.Records.Count);
            Assert.IsNull(rest.Result.ContinuationToken);

            var selected = await reader.QueryNativePredicateRecordsAsync(source,
                [
                    new NativeRecordFilter("id", CosmicQueryComparisonOperator.NotEqual, 1L),
                    new NativeRecordFilter("region", CosmicQueryComparisonOperator.Equal, "east")
                ], ["payload"], 1, settings);
            Assert.IsFalse(selected.IsError, selected.Message);
            var row = selected.Result.Single();
            Assert.AreEqual("[\"10\"]", row.NativeKey);
            Assert.AreEqual("wanted", row.Fields["payload"]);
            Assert.AreEqual(1, row.Fields.Count);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }
}
