using System.Net;
using NextGenSoftware.OASIS.API.HostMiddleware.HarnessSupport;
using NextGenSoftware.OASIS.Web7.WebAPI.IntegrationTests;

namespace NextGenSoftware.OASIS.Web7.WebAPI.TestHarness
{
    /// <summary>The shipping WEB7 host end to end on a LocalFileOASIS store. Exit code 1 when any check fails.</summary>
    internal static class Harness
    {
        private static Task<int> Main() => ApiHostHarness<global::Program>.RunAsync("WEB7", new SignedInTestCaller(), SignedInTestCaller.Header, async host =>
        {
            Guid caller = Guid.NewGuid();
            host.Check((await host.SendAsync(HttpMethod.Get, "/health")).Status == HttpStatusCode.OK, "health is public");
            host.Check((await host.SendAsync(HttpMethod.Get, "/v1/symbiosis/sessions/00000000-0000-0000-0000-000000000000")).Status == HttpStatusCode.Unauthorized, "an anonymous caller is refused");
            var (started, body) = await host.SendAsync(HttpMethod.Post, "/v1/symbiosis/sessions?consentGranted=true", caller);
            host.Check(started == HttpStatusCode.OK, "a signed-in avatar starts a session");
            string session = body?["result"]?["id"]?.GetValue<string>();
            host.Check((await host.SendAsync(HttpMethod.Get, $"/v1/symbiosis/sessions/{session}", caller)).Status == HttpStatusCode.OK, "the owner reads it");
            host.Check((await host.SendAsync(HttpMethod.Get, $"/v1/symbiosis/sessions/{session}", Guid.NewGuid())).Status == HttpStatusCode.NotFound, "another avatar does not");
            host.Check((await host.SendAsync(HttpMethod.Post, $"/v1/symbiosis/sessions/{session}/end", caller)).Status == HttpStatusCode.OK, "the owner ends it");
        });
    }
}
