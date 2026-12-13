using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.UpstashOASIS.IntegrationTests;

[TestClass]
public sealed class UpstashManagedNativeImportTests
{
    [TestMethod]
    [TestCategory("RequiresSetting")]
    public async Task ImportsAndProjectsApprovedManagedUpstashKeysWithoutWrites()
    {
        var endpoint = Environment.GetEnvironmentVariable("UPSTASH_CI_REST_URL");
        var credential = Environment.GetEnvironmentVariable("UPSTASH_CI_REST_TOKEN");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
            uri.Host.EndsWith(".upstash.io", StringComparison.OrdinalIgnoreCase) && uri.AbsolutePath == "/" &&
            uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment),
            "The approved native Upstash HTTPS endpoint is required.");
        Assert.IsFalse(string.IsNullOrWhiteSpace(credential), "The approved Upstash read token is required.");
        const string pattern = "track4:virtual:*";
        var connection = new NativeConnection
        {
            ["url"] = uri!.AbsoluteUri,
            ["token"] = credential!,
            ["patterns"] = pattern
        };
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var token = deadline.Token;
        using var provider = new UpstashOASIS("https://reader.invalid", "unused");
        var sources = await provider.ListNativeDataSourcesAsync(connection, token);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(pattern, sources.Result.Single().Name);

        var first = await provider.ReadNativeRecordsAsync(pattern, null!, 2, connection, token);
        Assert.IsFalse(first.IsError, first.Message);
        CollectionAssert.AreEqual(new[] { "track4:virtual:1", "track4:virtual:2" },
            first.Result.Records.Select(r => r.NativeKey).ToArray());
        Assert.AreEqual("7", first.Result.Records[0].Fields["rank"]);
        Assert.AreEqual(7L, first.Result.Records[1].Fields["rank"]);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await provider.ReadNativeRecordsAsync(pattern, first.Result.ContinuationToken, 2, connection, token);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual("track4:virtual:3", next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        KeyValuePair<string, object>[] predicates = [new("cohort", "fixture"), new("rank", 7L)];
        var result = await provider.QueryNativeRecordsAsync(pattern, predicates, ["label", "rank"], 1, connection, token);
        Assert.IsFalse(result.IsError, result.Message);
        var match = result.Result.Single();
        Assert.AreEqual("track4:virtual:2", match.NativeKey);
        Assert.AreEqual("numeric match", match.Fields["label"]);
        Assert.AreEqual(7L, match.Fields["rank"]);
        Assert.AreEqual(2, match.Fields.Count);

        var unchanged = await provider.ReadNativeRecordsAsync(pattern, null!, 3, connection, token);
        Assert.IsFalse(unchanged.IsError, unchanged.Message);
        CollectionAssert.AreEqual(new[] { "string control", "numeric match", "cohort control" },
            unchanged.Result.Records.Select(record => (string)record.Fields["label"]).ToArray());
    }
}
