using System.Net;
using NextGenSoftware.OASIS.API.HostMiddleware.HarnessSupport;
using NextGenSoftware.OASIS.Web9.WebAPI.IntegrationTests;

namespace NextGenSoftware.OASIS.Web9.WebAPI.TestHarness
{
    /// <summary>The shipping WEB9 host end to end on a LocalFileOASIS store. Exit code 1 when any check fails.</summary>
    internal static class Harness
    {
        private static Task<int> Main() => ApiHostHarness<global::Program>.RunAsync("WEB9", new SignedInTestCaller(), SignedInTestCaller.Header, async host =>
        {
            Guid caller = Guid.NewGuid();
            host.Check((await host.SendAsync(HttpMethod.Get, "/health")).Status == HttpStatusCode.OK, "health is public");
            host.Check((await host.SendAsync(HttpMethod.Get, "/v1/singularity/status")).Status == HttpStatusCode.Unauthorized, "an anonymous caller is refused");
            var (status, body) = await host.SendAsync(HttpMethod.Get, "/v1/singularity/status", caller);
            host.Check(status == HttpStatusCode.OK, "a signed-in avatar reads the status");
            host.Check(status == HttpStatusCode.OK && body["layers"].AsArray().Count == 5, "it reports the five layers");
            host.Check(status == HttpStatusCode.OK && !body.ToJsonString().Contains("127.0.0.1"), "it names no layer URL");
        });
    }
}
