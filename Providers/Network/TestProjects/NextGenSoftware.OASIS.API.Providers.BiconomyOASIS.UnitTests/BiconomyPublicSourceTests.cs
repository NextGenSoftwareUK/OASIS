using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.BiconomyOASIS.UnitTests;

[TestClass]
public sealed class BiconomyPublicSourceTests
{
    private static readonly string[] Keys = { "1", "10", "137" };

    private sealed class Endpoint : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, string> respond;
        public Endpoint(Func<HttpRequestMessage, string> respond) => this.respond = respond;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var body = respond(request);
            return Task.FromResult(new HttpResponseMessage(body == null ? HttpStatusCode.TooManyRequests : HttpStatusCode.OK)
            {
                Content = new StringContent(body ?? string.Empty, Encoding.UTF8, "application/json")
            });
        }
    }

    private static string Answer(HttpRequestMessage request)
    {
        return "{\"supportedChains\":[{\"chainId\":\"1\",\"name\":\"Ethereum\"},{\"chainId\":\"10\",\"name\":\"Optimism\"},{\"chainId\":\"137\",\"name\":\"Polygon\"}]}";
    }

    private static async Task<(int Full, int Subset)> Run(BiconomyPublicChainSource source, Guid owner)
    {
        var activation = await source.ActivateQuerySourceAsync(CancellationToken.None);
        Assert.IsFalse(activation.IsError, activation.Message);
        var (full, subset) = await CosmicCqlDemo.NativeIdentityWalkthrough.RunAsync(source, PType.BiconomyOASIS, owner,
            Keys.Select(source.LogicalId).ToArray(), System.IO.TextWriter.Null, CancellationToken.None);
        return (full.Count, subset.Count);
    }

    [TestMethod]
    public async Task IdentityLookupReturnsThreeThenTwo()
    {
        var owner = Guid.NewGuid();
        using var source = new BiconomyPublicChainSource(owner, Keys, new Endpoint(Answer));
        Assert.AreEqual((3, 2), await Run(source, owner));
    }

    [TestMethod]
    public async Task AnotherRecordInTheResponseFailsActivation()
    {
        using var source = new BiconomyPublicChainSource(Guid.NewGuid(), new[] { "1" }, new Endpoint(request => "{\"supportedChains\":[{\"chainId\":\"10\",\"name\":\"Optimism\"}]}"));
        var activation = await source.ActivateQuerySourceAsync(CancellationToken.None);
        Assert.IsTrue(activation.IsError);
        Assert.AreEqual("CQL_SOURCE_UNAVAILABLE", activation.ErrorCode);
    }

    [TestMethod]
    public async Task RateLimitFailsActivation()
    {
        using var source = new BiconomyPublicChainSource(Guid.NewGuid(), Keys, new Endpoint(_ => null));
        Assert.IsTrue((await source.ActivateQuerySourceAsync(CancellationToken.None)).IsError);
    }
}
