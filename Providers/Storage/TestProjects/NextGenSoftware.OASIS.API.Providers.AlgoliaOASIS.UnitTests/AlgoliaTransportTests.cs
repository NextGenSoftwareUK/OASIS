using System.Collections.Concurrent;
using System.Net;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;
using Provider = NextGenSoftware.OASIS.API.Providers.AlgoliaOASIS.AlgoliaOASIS;

namespace NextGenSoftware.OASIS.API.Providers.AlgoliaOASIS.UnitTests;

[TestClass]
public sealed class AlgoliaTransportTests
{
    /// <summary>Wire-level stand-in for the Algolia REST object and task routes.</summary>
    private sealed class Wire(HttpStatusCode writes) : HttpMessageHandler
    {
        private readonly ConcurrentDictionary<string, string> objects = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.AbsolutePath;
            HttpResponseMessage Reply(HttpStatusCode code, string body) => new(code) { Content = new StringContent(body) };
            if (path.Contains("/task/")) return Reply(HttpStatusCode.OK, "{\"status\":\"published\"}");
            if (path.EndsWith("/query")) return Reply(HttpStatusCode.OK, "{\"hits\":[]}");
            if (request.Method == HttpMethod.Put)
            {
                if (writes != HttpStatusCode.OK) return Reply(writes, "{}");
                objects[path] = await request.Content!.ReadAsStringAsync(token);
                return Reply(writes, "{\"taskID\":1}");
            }
            if (request.Method == HttpMethod.Delete) { objects.TryRemove(path, out _); return Reply(HttpStatusCode.OK, "{\"taskID\":2}"); }
            return objects.TryGetValue(path, out var found) ? Reply(HttpStatusCode.OK, found) : Reply(HttpStatusCode.NotFound, "{}");
        }
    }

    [TestMethod]
    public async Task NativeCqlReturnsSavedPublicHolonsOverTheWireFormat()
        => await NativeStorageCqlConformance.RunAsync(new Provider("app", "key", new Wire(HttpStatusCode.OK)),
            Console.Out, CancellationToken.None);

    [TestMethod]
    public async Task RejectedWriteIsReportedAsAnError()
    {
        var provider = new Provider("app", "key", new Wire(HttpStatusCode.Forbidden));
        var saved = await provider.SaveHolonAsync(new API.Core.Holons.Holon { Name = "refused" });
        Assert.IsTrue(saved.IsError);
    }
}
