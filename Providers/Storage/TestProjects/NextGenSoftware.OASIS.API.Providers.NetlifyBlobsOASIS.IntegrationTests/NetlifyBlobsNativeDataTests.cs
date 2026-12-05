using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.NetlifyBlobsOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class NetlifyBlobsNativeDataTests
{
    [TestMethod]
    public async Task ReadsApplicationBlobsAndVirtuallyProjectsTheExactStoredBytes()
    {
        var nativeOrigin = Environment.GetEnvironmentVariable("OASIS_NETLIFY_NATIVE_ENDPOINT");
        Assert.IsTrue(Uri.TryCreate(nativeOrigin, UriKind.Absolute, out var origin)
            && origin.IsLoopback && origin.Scheme == "http", "The official isolated Netlify runtime is required.");
        var token = Environment.GetEnvironmentVariable("OASIS_NETLIFY_NATIVE_TOKEN");
        Assert.IsFalse(string.IsNullOrWhiteSpace(token), "A fixture runtime token is required.");
        const string site = "track4-site";
        var store = "app-" + Guid.NewGuid().ToString("N");
        var storePath = site + "/" + Uri.EscapeDataString("site:" + store) + "/";
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var direct = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        {
            BaseAddress = origin
        };
        direct.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await PutAsync(direct, storePath + "app/alpha", Encoding.UTF8.GetBytes("original-alpha"), deadline.Token);
            await PutAsync(direct, storePath + "app/omega", [0, 255, 13, 10], deadline.Token);
            await PutAsync(direct, storePath + "elsewhere", Encoding.UTF8.GetBytes("different prefix"), deadline.Token);
            var reader = new NetlifyBlobsNativeDataReader();
            var connection = new NativeConnection
            {
                ["siteId"] = site,
                ["storeName"] = store,
                ["accessToken"] = token!,
                ["runtimeEndpoint"] = nativeOrigin!,
                ["prefix"] = "app/"
            };

            var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(store, sources.Result.Single().Name);
            var first = await reader.ReadNativeRecordsAsync(store, null, 1, connection, deadline.Token);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual("app/alpha", first.Result.Records.Single().NativeKey);
            Assert.AreEqual("original-alpha", first.Result.Records.Single().Fields["text"]);
            var next = await reader.ReadNativeRecordsAsync(store, first.Result.ContinuationToken, 1, connection, deadline.Token);
            Assert.IsFalse(next.IsError, next.Message);
            Assert.AreEqual("app/omega", next.Result.Records.Single().NativeKey);
            Assert.IsNull(next.Result.ContinuationToken);
            var query = await reader.QueryNativeRecordsAsync(store, "key", "app/omega", ["valueBase64"], 1, connection, deadline.Token);
            Assert.IsFalse(query.IsError, query.Message);
            Assert.AreEqual("app/omega", query.Result.Single().NativeKey);
            Assert.AreEqual("AP8NCg==", query.Result.Single().Fields["valueBase64"]);
            CollectionAssert.AreEqual(new byte[] { 0, 255, 13, 10 },
                await direct.GetByteArrayAsync(storePath + "app/omega", deadline.Token));
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            foreach (var key in new[] { "app/alpha", "app/omega", "elsewhere" })
            {
                using var deletion = await direct.DeleteAsync(storePath + key, cleanup.Token);
                if (deletion.StatusCode != HttpStatusCode.NotFound)
                    deletion.EnsureSuccessStatusCode();
            }
        }
    }

    private static async Task PutAsync(HttpClient direct, string path, byte[] bytes, CancellationToken token)
    {
        using var body = new ByteArrayContent(bytes);
        body.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var reply = await direct.PutAsync(path, body, token);
        reply.EnsureSuccessStatusCode();
    }
}
