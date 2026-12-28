using System.Net;
using NextGenSoftware.OASIS.API.HostMiddleware.HarnessSupport;
using NextGenSoftware.OASIS.Web8.WebAPI.IntegrationTests;

namespace NextGenSoftware.OASIS.Web8.WebAPI.TestHarness
{
    /// <summary>The shipping WEB8 host end to end on a LocalFileOASIS store. Exit code 1 when any check fails.</summary>
    internal static class Harness
    {
        private static Task<int> Main() => ApiHostHarness<global::Program>.RunAsync("WEB8", new SignedInTestCaller(), SignedInTestCaller.Header, async host =>
        {
            Guid caller = Guid.NewGuid();
            host.Check((await host.SendAsync(HttpMethod.Get, "/health")).Status == HttpStatusCode.OK, "health is public");
            host.Check((await host.SendAsync(HttpMethod.Get, "/v1/mesh/nodes")).Status == HttpStatusCode.Unauthorized, "an anonymous caller is refused");
            var (registered, body) = await host.SendAsync(HttpMethod.Post, "/v1/mesh/nodes", caller,
                new { name = "harness", type = "Relay", endpointUrl = "https://1.1.1.1/mesh", isSovereign = true });
            host.Check(registered == HttpStatusCode.OK, "a signed-in avatar registers a node");
            string node = body?["result"]?["id"]?.GetValue<string>();
            var (listed, nodes) = await host.SendAsync(HttpMethod.Get, "/v1/mesh/nodes", caller);
            host.Check(listed == HttpStatusCode.OK && nodes["result"].AsArray().Any(x => x["id"].GetValue<string>() == node), "the node is listed");
            host.Check((await host.SendAsync(HttpMethod.Post, $"/v1/mesh/nodes/{node}/heartbeat", caller)).Status == HttpStatusCode.OK, "the owner sends a heartbeat");
            host.Check((await host.SendAsync(HttpMethod.Post, $"/v1/mesh/nodes/{node}/heartbeat", Guid.NewGuid())).Status == HttpStatusCode.Forbidden, "another avatar may not");
        });
    }
}
