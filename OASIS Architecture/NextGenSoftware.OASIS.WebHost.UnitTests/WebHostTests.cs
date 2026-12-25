using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Xunit;

namespace NextGenSoftware.OASIS.WebHost.UnitTests
{
    public class WebHostTests
    {
        private static AuthorizationFilterContext Filter(HttpContext http) =>
            new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), new List<IFilterMetadata>());

        private static HttpContext Session(Guid avatar, string claim)
        {
            var http = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("id", claim) }, "Bearer"))
            };
            http.Items["AvatarId"] = avatar;
            return http;
        }

        [Fact]
        public void ValidatedSessionNeedsMatchingIdentity()
        {
            var avatar = Guid.NewGuid();
            var allowed = Filter(Session(avatar, avatar.ToString()));
            new ValidatedSessionAuthorizeAttribute().OnAuthorization(allowed);
            var refused = Filter(Session(avatar, Guid.NewGuid().ToString()));
            new ValidatedSessionAuthorizeAttribute().OnAuthorization(refused);

            Assert.Null(allowed.Result);
            Assert.Equal(401, Assert.IsType<JsonResult>(refused.Result).StatusCode);
        }

        [Fact]
        public void LoadedAvatarIsRequired()
        {
            var context = Filter(new DefaultHttpContext());
            new LoadedAvatarAuthorizeAttribute().OnAuthorization(context);

            Assert.Equal(401, Assert.IsType<JsonResult>(context.Result).StatusCode);
        }

        [Theory]
        [InlineData("/api/thing", true)]
        [InlineData("/health", false)]
        [InlineData("/swagger/index.html", false)]
        public void OnlyServiceRequestsAreMetered(string path, bool metered)
        {
            var http = new DefaultHttpContext();
            http.Request.Method = "POST";
            http.Request.Path = path;
            http.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(), "test"));

            var policy = IncludedRequestPolicy.Resolve(http, "web-test-v1");

            Assert.Equal(metered, policy != null);
            if (metered) Assert.Equal("web-test-v1", policy.PricingCatalogueVersion);
        }

        [Fact]
        public async Task MalformedAuthorizationIsRefused()
        {
            var reached = false;
            var http = new DefaultHttpContext();
            http.Response.Body = new MemoryStream();
            http.Request.Headers.Authorization = "Basic abc";

            await new JwtMiddleware(_ => { reached = true; return Task.CompletedTask; }).Invoke(http);

            Assert.False(reached);
            Assert.Equal(401, http.Response.StatusCode);
        }

        [Fact]
        public async Task RequestsWithoutAuthorizationPassThrough()
        {
            var reached = false;
            await new JwtMiddleware(_ => { reached = true; return Task.CompletedTask; }).Invoke(new DefaultHttpContext());

            Assert.True(reached);
        }
    }
}
