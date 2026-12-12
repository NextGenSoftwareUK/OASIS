using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.GoldskyOASIS.UnitTests;

[TestClass]
public sealed class GoldskyPublicSourceTests
{
    private static readonly Uri Subgraph = new("https://api.goldsky.com/api/public/project_x/subgraphs/s/1/gn");
    private static readonly string[] Ids = { "0xa-0", "0xb-1", "0xc-2" };

    private sealed class Endpoint : HttpMessageHandler
    {
        private readonly Func<string, string> answeredId;
        public Endpoint(Func<string, string> answeredId) => this.answeredId = answeredId;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            using var body = JsonDocument.Parse(await request.Content.ReadAsStringAsync(token));
            var id = answeredId(body.RootElement.GetProperty("query").GetString().Split('"')[1]);
            var json = id == null ? "{\"data\":{\"buy\":null}}" : "{\"data\":{\"buy\":{\"id\":\"" + id + "\",\"buyer\":\"0x1\"}}}";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    private static GoldskyPublicSubgraphSource Source(Guid owner, Func<string, string> answer)
        => new(owner, Subgraph, "buy", new[] { "buyer" }, Ids, new Endpoint(answer));

    [TestMethod]
    public async Task IdentityLookupReturnsThreeThenTwo()
    {
        var owner = Guid.NewGuid();
        using var source = Source(owner, id => id);
        var activation = await source.ActivateQuerySourceAsync(CancellationToken.None);
        Assert.IsFalse(activation.IsError, activation.Message);
        var (full, subset) = await CosmicCqlDemo.NativeIdentityWalkthrough.RunAsync(source, PType.GoldskyOASIS, owner,
            Ids.Select(source.LogicalId).ToArray(), System.IO.TextWriter.Null, CancellationToken.None);
        Assert.AreEqual((3, 2), (full.Count, subset.Count));
    }

    [DataTestMethod, DataRow("other"), DataRow(null)]
    public async Task MissingOrDifferentEntityFailsActivation(string answered)
    {
        using var source = Source(Guid.NewGuid(), _ => answered);
        var activation = await source.ActivateQuerySourceAsync(CancellationToken.None);
        Assert.AreEqual("CQL_SOURCE_UNAVAILABLE", activation.ErrorCode);
    }

    [DataTestMethod]
    [DataRow("https://example.com/api/public/x", "buy", "buyer")]
    [DataRow("https://api.goldsky.com/api/private/x", "buy", "buyer")]
    [DataRow("https://api.goldsky.com/api/public/x", "buy}", "buyer")]
    [DataRow("https://api.goldsky.com/api/public/x", "buy", "a b")]
    public void UnsafeConfigurationIsRejected(string endpoint, string entity, string field)
        => Assert.ThrowsException<ArgumentException>(() =>
            new GoldskyPublicSubgraphSource(Guid.NewGuid(), new Uri(endpoint), entity, new[] { field }, Ids));
}
