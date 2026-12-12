using System;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Text;
using System.Text.Json;
using Xunit;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Providers.IPFSOASIS.IntegrationTests;

[CollectionDefinition("Native data connection admission", DisableParallelization = true)]
public sealed class NativeDataConnectionAdmissionCollection { }

[Collection("Native data connection admission")]
public class IpfsNativeDataAcceptanceTests
{
    [Fact]
    public async Task DirectoryPagesAndVirtualQueriesKeepTheSameContentIdentity()
    {
        Assert.Equal("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var api = new Uri(Environment.GetEnvironmentVariable("IPFSOASIS_TEST_API")
            ?? throw new InvalidOperationException("The disposable CI Kubo endpoint is required."));
        Assert.True(api.IsLoopback && api.Scheme == "http");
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
            Assert.False(sources.IsError, sources.Message);
            Assert.Equal(2L, sources.Result.Single().EstimatedRecordCount);

            var first = await reader.ReadNativeRecordsAsync(path, null, 1, connection);
            Assert.False(first.IsError, first.Message);
            Assert.Equal("a.txt", first.Result.Records.Single().NativeKey);
            Assert.NotNull(first.Result.ContinuationToken);
            var next = await reader.ReadNativeRecordsAsync(path, first.Result.ContinuationToken, 1, connection);
            Assert.False(next.IsError, next.Message);
            Assert.Equal("b.txt", next.Result.Records.Single().NativeKey);

            var query = await reader.QueryNativeRecordsAsync(path, "name", "b.txt", new[] { "cid" }, 1, connection);
            Assert.False(query.IsError, query.Message);
            var matched = query.Result.Single();
            Assert.Equal(next.Result.Records.Single().NativeKey, matched.NativeKey);
            Assert.Equal(next.Result.Records.Single().Fields["cid"], matched.Fields.Single().Value);
            var cid = (string)matched.Fields["cid"];
            using var content = await http.PostAsync(new Uri(api, "/api/v0/cat?arg=" + Uri.EscapeDataString(cid)), null);
            content.EnsureSuccessStatusCode();
            Assert.Equal("banana", await content.Content.ReadAsStringAsync());
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }
}
