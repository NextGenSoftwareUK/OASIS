using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.CloudflareOASIS.IntegrationTests;

[TestClass]
public class CloudflareKvNativeDataTests
{
    [TestMethod]
    public async Task ReadsPagedApplicationKeysAndVirtuallyProjectsTheOriginalWorkerdValue()
    {
        var endpoint = Environment.GetEnvironmentVariable("OASIS_TRACK4_WORKERS_KV");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var fixture)
            && fixture.IsLoopback && fixture.Scheme == "http"
            && fixture.AbsolutePath == "/cdn-cgi/explorer/api/", "The official loopback KV Explorer is required.");

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var reader = new CloudflareNativeDataReader(() => new LocalExplorerHandler(fixture!));
        var connection = new NativeConnection
        {
            ["accountId"] = "fixtureaccount",
            ["namespaceId"] = "oasisfixture",
            ["apiToken"] = "fixture-read-token",
            ["prefix"] = "app:"
        };

        var sources = await reader.ListNativeDataSourcesAsync(connection, timeout.Token);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual("app:", sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync("app:", null, 1, connection, timeout.Token);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("app:00", first.Result.Records.Single().NativeKey);
        Assert.AreEqual("original-00", first.Result.Records.Single().Fields["text"]);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync("app:", first.Result.ContinuationToken, 1, connection, timeout.Token);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual("app:01", second.Result.Records.Single().NativeKey);

        // This record falls beyond the first remote key-list page.
        var query = await reader.QueryNativeRecordsAsync("app:", "key", "app:zz%", ["valueBase64"], 1, connection, timeout.Token);
        Assert.IsFalse(query.IsError, query.Message);
        Assert.AreEqual("app:zz%", query.Result.Single().NativeKey);
        Assert.AreEqual("AP8NCg==", query.Result.Single().Fields["valueBase64"]);

        var rejected = await reader.ListNativeDataSourcesAsync(
            new NativeConnection(connection) { ["prefix"] = "oasis/private/" }, timeout.Token);
        Assert.IsTrue(rejected.IsError);
        using var transport = new HttpClient();
        var original = await transport.GetByteArrayAsync(
            new Uri(fixture!, "storage/kv/namespaces/oasisfixture/values/app%3Azz%25"), timeout.Token);
        CollectionAssert.AreEqual(new byte[] { 0, 255, 13, 10 }, original);
    }

    // The hosted REST and official Local Explorer share the KV resource paths.
    // Redirect only the fixture's exact account to the loopback engine and retain its real responses.
    private sealed class LocalExplorerHandler(Uri fixture) : DelegatingHandler(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false
    })
    {
        private const string AccountPath = "/client/v4/accounts/fixtureaccount/";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var original = request.RequestUri!;
            if (request.Method != HttpMethod.Get || original.Host != "api.cloudflare.com" ||
                !original.AbsolutePath.StartsWith(AccountPath, StringComparison.Ordinal) ||
                request.Headers.Authorization?.Parameter != "fixture-read-token")
                throw new InvalidOperationException("Unexpected Workers KV fixture request.");

            request.RequestUri = new Uri(fixture, original.PathAndQuery[AccountPath.Length..]);
            request.Headers.Authorization = null;
            return base.SendAsync(request, cancellationToken);
        }
    }
}
