using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Providers.IPFSOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public class IpfsNativeDataAcceptanceTests
{
    [TestMethod]
    public async Task DirectoryPagesAndVirtualQueriesKeepTheSameContentIdentity()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var api = new Uri(Environment.GetEnvironmentVariable("IPFSOASIS_TEST_API")
            ?? throw new InvalidOperationException("The disposable CI Kubo endpoint is required."));
        Assert.IsTrue(api.IsLoopback && api.Scheme == "http");
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        using var files = new MultipartFormDataContent();
        files.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("apple")), "file", "a.txt");
        files.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("banana")), "file", "b.txt");
        using var response = await http.PostAsync(new Uri(api, "/api/v0/add?wrap-with-directory=true&pin=false"), files);
        response.EnsureSuccessStatusCode();
        var lines = (await response.Content.ReadAsStringAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        using var directory = JsonDocument.Parse(lines.Last());
        var path = "/ipfs/" + directory.RootElement.GetProperty("Hash").GetString();

        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            INativeDataQueryProvider reader = new IPFSOASIS(new OASISDNA());
            var connection = new NativeConnection { ["apiUrl"] = api.AbsoluteUri, ["paths"] = path };
            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(2L, sources.Result.Single().EstimatedRecordCount);

            var first = await reader.ReadNativeRecordsAsync(path, null, 1, connection);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual("a.txt", first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var next = await reader.ReadNativeRecordsAsync(path, first.Result.ContinuationToken, 1, connection);
            Assert.IsFalse(next.IsError, next.Message);
            Assert.AreEqual("b.txt", next.Result.Records.Single().NativeKey);

            var query = await reader.QueryNativeRecordsAsync(path, "name", "b.txt", new[] { "cid" }, 1, connection);
            Assert.IsFalse(query.IsError, query.Message);
            var matched = query.Result.Single();
            Assert.AreEqual(next.Result.Records.Single().NativeKey, matched.NativeKey);
            Assert.AreEqual(next.Result.Records.Single().Fields["cid"], matched.Fields.Single().Value);
            var cid = (string)matched.Fields["cid"];
            using var content = await http.PostAsync(new Uri(api, "/api/v0/cat?arg=" + Uri.EscapeDataString(cid)), null);
            content.EnsureSuccessStatusCode();
            Assert.AreEqual("banana", await content.Content.ReadAsStringAsync());
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }
}
