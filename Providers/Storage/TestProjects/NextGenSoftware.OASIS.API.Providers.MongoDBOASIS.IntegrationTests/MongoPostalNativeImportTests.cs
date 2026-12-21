using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.IntegrationTests;

[TestClass]
public sealed class MongoPostalNativeImportTests
{
    [TestMethod]
    public async Task ImportsAndProjectsThePublisherPostalCodeCollection()
    {
        var portSetting = Environment.GetEnvironmentVariable("OASIS_MONGO_POSTAL_PORT");
        Assert.IsTrue(int.TryParse(portSetting, out var port) && port is >= 1024 and <= 65535,
            "The qualification workflow must publish the disposable MongoDB engine on a loopback port.");
        const string source = "zips";
        var provider = new MongoDBOASIS(
            $"mongodb://127.0.0.1:{port}/?directConnection=true&serverSelectionTimeoutMS=5000",
            "oasis_track4_postal_host")
        {
            NativeImportDatabaseName = "oasis_track4_postal_source"
        };

        try
        {
            var activation = await provider.ActivateProviderAsync();
            Assert.IsFalse(activation.IsError, activation.Message);

            var sources = await provider.ListNativeDataSourcesAsync();
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(29353L, sources.Result.Single(item => item.Name == source).EstimatedRecordCount);

            var first = await provider.ReadNativeRecordsAsync(source, null!, 1);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual("\"01001\"", first.Result.Records.Single().NativeKey);
            Assert.AreEqual("AGAWAM", first.Result.Records.Single().Fields["city"]);
            Assert.IsNotNull(first.Result.ContinuationToken);

            var second = await provider.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1);
            Assert.IsFalse(second.IsError, second.Message);
            var document = second.Result.Records.Single();
            Assert.AreEqual("\"01002\"", document.NativeKey);

            KeyValuePair<string, object>[] exactMatches = [new("city", "CUSHMAN"), new("state", "MA")];
            var projected = await provider.QueryNativeRecordsAsync(source, exactMatches, ["city", "pop"], 1);
            Assert.IsFalse(projected.IsError, projected.Message);
            var match = projected.Result.Single();
            Assert.AreEqual(document.NativeKey, match.NativeKey);
            Assert.AreEqual("CUSHMAN", match.Fields["city"]);
            Assert.AreEqual(36963, match.Fields["pop"]);
            Assert.AreEqual(2, match.Fields.Count);
        }
        finally
        {
            await provider.DeActivateProviderAsync();
        }
    }
}
