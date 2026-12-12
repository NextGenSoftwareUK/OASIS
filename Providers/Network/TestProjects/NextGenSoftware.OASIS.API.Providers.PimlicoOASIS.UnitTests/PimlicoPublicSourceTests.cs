using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.PimlicoOASIS.UnitTests;

[TestClass]
public sealed class PimlicoPublicSourceTests
{
    private static readonly string[] Keys = { "1", "10", "8453" };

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
        return "{\"result\":[\"0x0000000071727De22E5E9d8BAf0edAc6f37da032\"]}";
    }

    private static async Task<(int Full, int Subset)> Run(PimlicoPublicEntryPointSource source, Guid owner)
    {
        var activation = await source.ActivateQuerySourceAsync(CancellationToken.None);
        Assert.IsFalse(activation.IsError, activation.Message);
        var (full, subset) = await CosmicCqlDemo.NativeIdentityWalkthrough.RunAsync(source, PType.PimlicoOASIS, owner,
            Keys.Select(source.LogicalId).ToArray(), System.IO.TextWriter.Null, CancellationToken.None);
        return (full.Count, subset.Count);
    }

    [TestMethod]
    public async Task IdentityLookupReturnsThreeThenTwo()
    {
        var owner = Guid.NewGuid();
        using var source = new PimlicoPublicEntryPointSource(owner, Keys, new Endpoint(Answer));
        Assert.AreEqual((3, 2), await Run(source, owner));
    }

    [TestMethod]
    public async Task AnotherRecordInTheResponseFailsActivation()
    {
        using var source = new PimlicoPublicEntryPointSource(Guid.NewGuid(), new[] { "1" }, new Endpoint(request => "{\"result\":[]}"));
        var activation = await source.ActivateQuerySourceAsync(CancellationToken.None);
        Assert.IsTrue(activation.IsError);
        Assert.AreEqual("CQL_SOURCE_UNAVAILABLE", activation.ErrorCode);
    }

    [TestMethod]
    public async Task RateLimitFailsActivation()
    {
        using var source = new PimlicoPublicEntryPointSource(Guid.NewGuid(), Keys, new Endpoint(_ => null));
        Assert.IsTrue((await source.ActivateQuerySourceAsync(CancellationToken.None)).IsError);
    }
}
