using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.UpstashOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public sealed class UpstashNativeVirtualRestTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ProjectsExactTypedFieldsFromDisposableRedisOverRest()
    {
        var token = Environment.GetEnvironmentVariable("OASIS_UPSTASH_VIRTUAL_TOKEN");
        Assert.IsFalse(string.IsNullOrWhiteSpace(token), "The disposable Redis REST proxy fixture is required.");
        var connection = new NativeConnection
        {
            ["url"] = "http://127.0.0.1:18079/",
            ["token"] = token!,
            ["patterns"] = "track4:virtual:*"
        };
        using var provider = new UpstashOASIS("https://reader.invalid", "unused");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            KeyValuePair<string, object>[] predicates = [new("cohort", "fixture"), new("rank", 7L)];
            var result = await provider.QueryNativeRecordsAsync("track4:virtual:*", predicates, ["label", "rank"], 1, connection);
            Assert.IsFalse(result.IsError, result.Message);
            var row = result.Result.Single();
            Assert.AreEqual("track4:virtual:2", row.NativeKey);
            Assert.AreEqual("numeric match", row.Fields["label"]);
            Assert.AreEqual(7L, row.Fields["rank"]);
            Assert.AreEqual(2, row.Fields.Count);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }
}
