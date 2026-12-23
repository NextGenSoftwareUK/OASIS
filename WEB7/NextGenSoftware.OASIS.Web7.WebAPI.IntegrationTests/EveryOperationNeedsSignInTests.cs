using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Services.Hosting;

namespace NextGenSoftware.OASIS.Web7.WebAPI.IntegrationTests
{
    /// <summary>Lists every endpoint the real host maps (REST, GraphQL and gRPC) and fails if one is open.</summary>
    [TestClass]
    public sealed class EveryOperationNeedsSignInTests
    {
        [TestMethod]
        public async Task EveryMappedOperationNeedsASignIn()
        {
            var services = TestHost.Factory.Services;
            var endpoints = services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();
            var routes = endpoints.Select(e => "/" + e.RoutePattern.RawText.TrimStart('/')).ToList();
            foreach (var expected in new[] { "/v1/symbiosis/sessions", "/graphql", "/oasis.web7.SymbiosisService/" })
                Assert.IsTrue(routes.Any(route => route.StartsWith(expected, StringComparison.OrdinalIgnoreCase)), expected + " is missing from " + string.Join(", ", routes));

            var open = endpoints.Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() != null)
                .Select(e => "/" + e.RoutePattern.RawText.TrimStart('/')).Where(route => route != "/" && route != "/health").ToList();
            Assert.AreEqual(0, open.Count, "Open: " + string.Join(", ", open));

            // Whatever carries no rule of its own falls back to the sign-in policy.
            var options = services.GetRequiredService<IOptions<AuthorizationOptions>>().Value;
            Assert.AreSame(options.GetPolicy(SignedInAvatarAccess.PolicyName), options.FallbackPolicy);
            Assert.AreSame(options.FallbackPolicy, await services.GetRequiredService<IAuthorizationPolicyProvider>().GetDefaultPolicyAsync());
        }
    }
}
