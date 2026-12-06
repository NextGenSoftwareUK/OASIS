using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    public class SecurityHeadersMiddlewareTests
    {
        private static HttpContext Context(string scheme, string path)
        {
            var context = new DefaultHttpContext();
            context.Request.Scheme = scheme;
            context.Request.Path = path;
            return context;
        }

        [Fact]
        public void Https_api_response_gets_all_baseline_headers()
        {
            var context = Context("https", "/api/avatar/get-all-avatars");
            SecurityHeadersMiddleware.Apply(context);
            var h = context.Response.Headers;
            Assert.Equal("nosniff", h["X-Content-Type-Options"]);
            Assert.Equal("DENY", h["X-Frame-Options"]);
            Assert.Equal("no-referrer", h["Referrer-Policy"]);
            Assert.Equal("max-age=31536000; includeSubDomains", h["Strict-Transport-Security"]);
            Assert.Equal("default-src 'none'; frame-ancestors 'none'", h["Content-Security-Policy"]);
        }

        [Fact]
        public void Plain_http_gets_no_hsts_and_swagger_keeps_its_scripts()
        {
            var context = Context("http", "/swagger/index.html");
            SecurityHeadersMiddleware.Apply(context);
            Assert.False(context.Response.Headers.ContainsKey("Strict-Transport-Security"));
            Assert.False(context.Response.Headers.ContainsKey("Content-Security-Policy"));
            Assert.Equal("nosniff", context.Response.Headers["X-Content-Type-Options"]);
        }
    }
}
