using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS.UnitTests;

/// <summary>Refusals and missing keys through the real provider, with the server's answer supplied at the HTTP layer.</summary>
[TestClass]
public class BlockscoutRefusalTests
{
    private sealed class Answer(HttpStatusCode status, string mediaType, string body) : HttpMessageHandler
    {
        public int Calls;
        public HttpRequestMessage Last;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++; Last = request;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) });
        }
    }

    [DataTestMethod]
    [DataRow(401, "application/json", "HTTP 401")]
    [DataRow(403, "text/html", "HTTP 403, with a web page")]
    [DataRow(402, "application/json", "HTTP 402")]
    [DataRow(429, "application/json", "limit reached")]
    [DataRow(200, "text/html", "web page instead of data")]
    public async Task A_refusal_says_what_to_set_instead_of_failing_to_parse(int status, string mediaType, string expected)
    {
        var provider = new BlockscoutOASIS("http://127.0.0.1:1/api/v2", new Answer((HttpStatusCode)status, mediaType, "<!DOCTYPE html>"));
        var activation = await provider.ActivateProviderAsync();
        Assert.IsTrue(activation.IsError);
        StringAssert.Contains(activation.Message, expected);
        StringAssert.Contains(activation.Message, "https://dev.blockscout.com");
        var block = await provider.LoadHolonAsync("1");
        Assert.IsTrue(block.IsError);
        StringAssert.Contains(block.Message, expected);
    }

    [TestMethod]
    public async Task A_server_error_is_still_an_http_error()
    {
        var provider = new BlockscoutOASIS("http://127.0.0.1:1/api/v2", new Answer(HttpStatusCode.BadGateway, "text/html", "<html>"));
        var activation = await provider.ActivateProviderAsync();
        Assert.IsTrue(activation.IsError);
        StringAssert.Contains(activation.Message, "502");
    }

    [TestMethod]
    public async Task The_default_api_without_a_key_is_refused_before_any_call()
    {
        var activation = await new BlockscoutOASIS().ActivateProviderAsync();
        Assert.IsTrue(activation.IsError);
        StringAssert.Contains(activation.Message, "OASIS.StorageProviders.BlockscoutOASIS.ApiKey");
    }

    [TestMethod]
    public void The_key_is_required_only_by_the_pro_api_host()
    {
        Assert.ThrowsException<BlockscoutRefusedException>(() => BlockscoutApi.RequireKey(new Uri(BlockscoutApi.DefaultBaseUrl), ""));
        BlockscoutApi.RequireKey(new Uri(BlockscoutApi.DefaultBaseUrl), "proapi_test");
        BlockscoutApi.RequireKey(new Uri("https://explorer.example/api/v2"), "");
        Assert.AreEqual("Bearer proapi_test", BlockscoutApi.Authorization("proapi_test").ToString());
    }

    [TestMethod]
    public async Task The_query_source_sends_the_key_only_to_the_pro_api_and_reports_a_refusal()
    {
        const string address = "0x00000000219ab540356cbb839cbe05303d7705fa";
        foreach (var (url, sent) in new[] { (BlockscoutApi.DefaultBaseUrl, "Bearer proapi_test"), ("https://explorer.example/api/v2", null) })
        {
            var answer = new Answer(HttpStatusCode.Unauthorized, "application/json", "{}");
            using var client = new HttpClient(answer);
            var source = new BlockscoutOASIS(client, new Uri(url + "/"), new[] { address }, Guid.NewGuid(), apiKey: "proapi_test");
            var activation = await source.ActivateQuerySourceAsync(default);
            Assert.IsTrue(activation.IsError);
            StringAssert.Contains(activation.Message, "HTTP 401");
            Assert.AreEqual(sent, answer.Last.Headers.Authorization?.ToString());
        }
    }

    [TestMethod]
    public async Task The_query_source_without_a_key_names_the_setting_and_makes_no_call()
    {
        var answer = new Answer(HttpStatusCode.OK, "application/json", "{}");
        using var client = new HttpClient(answer);
        var source = new BlockscoutOASIS(client, new Uri(BlockscoutApi.DefaultBaseUrl + "/"),
            new[] { "0x00000000219ab540356cbb839cbe05303d7705fa" }, Guid.NewGuid());
        var activation = await source.ActivateQuerySourceAsync(default);
        Assert.IsTrue(activation.IsError);
        StringAssert.Contains(activation.Message, "ApiKey");
        Assert.AreEqual(0, answer.Calls);
    }
}
