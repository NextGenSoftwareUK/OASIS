using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.FarcasterOASIS.UnitTests;

[TestClass]
public sealed class FarcasterPublicSourceTests
{
    private static readonly string[] Keys = { "2", "3", "5650" };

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
        var fid = request.RequestUri.Query.Split('=')[1];
        return "{\"messages\":[{\"data\":{\"fid\":" + fid + ",\"userDataBody\":{\"type\":\"USER_DATA_TYPE_DISPLAY\",\"value\":\"User " + fid + "\"}}}]}";
    }

    private static async Task<(int Full, int Subset)> Run(FarcasterPublicProfileSource source, Guid owner)
    {
        var activation = await source.ActivateQuerySourceAsync(CancellationToken.None);
        Assert.IsFalse(activation.IsError, activation.Message);
        var (full, subset) = await CosmicCqlDemo.NativeIdentityWalkthrough.RunAsync(source, PType.FarcasterOASIS, owner,
            Keys.Select(source.LogicalId).ToArray(), System.IO.TextWriter.Null, CancellationToken.None);
        return (full.Count, subset.Count);
    }

    [TestMethod]
    public async Task IdentityLookupReturnsThreeThenTwo()
    {
        var owner = Guid.NewGuid();
        using var source = new FarcasterPublicProfileSource(owner, Keys, new Endpoint(Answer));
        Assert.AreEqual((3, 2), await Run(source, owner));
    }

    [TestMethod]
    public async Task AnotherRecordInTheResponseFailsActivation()
    {
        using var source = new FarcasterPublicProfileSource(Guid.NewGuid(), new[] { "2" }, new Endpoint(request => "{\"messages\":[{\"data\":{\"fid\":3}}]}"));
        var activation = await source.ActivateQuerySourceAsync(CancellationToken.None);
        Assert.IsTrue(activation.IsError);
        Assert.AreEqual("CQL_SOURCE_UNAVAILABLE", activation.ErrorCode);
    }

    [TestMethod]
    public async Task RateLimitFailsActivation()
    {
        using var source = new FarcasterPublicProfileSource(Guid.NewGuid(), Keys, new Endpoint(_ => null));
        Assert.IsTrue((await source.ActivateQuerySourceAsync(CancellationToken.None)).IsError);
    }
}
