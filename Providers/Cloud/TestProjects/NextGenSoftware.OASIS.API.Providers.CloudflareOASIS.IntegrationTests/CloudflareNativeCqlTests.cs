using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;
using Provider = NextGenSoftware.OASIS.API.Providers.CloudflareOASIS.CloudflareOASIS;

namespace NextGenSoftware.OASIS.API.Providers.CloudflareOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class CloudflareNativeCqlTests
{
    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task NativeCqlReturnsSavedPublicHolons()
    {
        var endpoint = new Uri(Environment.GetEnvironmentVariable("OASIS_TRACK4_WORKERS_KV")
            ?? throw new InvalidOperationException("OASIS_TRACK4_WORKERS_KV is required."));
        Assert.IsTrue(endpoint.IsLoopback, "Only the owned loopback fixture is used.");
        using var http = new HttpClient(new LoopbackExplorer(endpoint));
        var key = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        using var provider = new Provider("fixtureaccount", "oasisfixture", "fixture-write-token", http, () => key);
        await NativeStorageCqlConformance.RunAsync(provider, Console.Out, CancellationToken.None);
    }

    private sealed class LoopbackExplorer(Uri fixture) : DelegatingHandler(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
    {
        private const string AccountPath = "/client/v4/accounts/fixtureaccount/";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var original = request.RequestUri!;
            if (original.Host != "api.cloudflare.com" || !original.AbsolutePath.StartsWith(AccountPath, StringComparison.Ordinal))
                throw new InvalidOperationException("Unexpected Workers KV fixture request.");
            request.RequestUri = new Uri(fixture, original.PathAndQuery[AccountPath.Length..]);
            request.Headers.Authorization = null;
            return base.SendAsync(request, cancellationToken);
        }
    }
}
