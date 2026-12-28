using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.IdentityModel.Tokens;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Web10.WebAPI.Middleware;
using NextGenSoftware.OASIS.WebHost;
using AuthorizeAttribute = NextGenSoftware.OASIS.Web10.WebAPI.Attributes.AuthorizeAttribute;

namespace NextGenSoftware.OASIS.Web10.WebAPI.UnitTests
{
    /// <summary>The WEB10 host's own middleware and filters, run directly. Signed: Tess (Claude).</summary>
    [TestClass]
    public sealed class HostPieceTests
    {
        private const string Secret = "unit-test-signing-secret-of-at-least-32-bytes";
        private OASISDNA _previousDna;

        [TestInitialize]
        public void Start() => _previousDna = OASISBootLoader.OASISBootLoader.OASISDNA;

        [TestCleanup]
        public void Stop() => OASISBootLoader.OASISBootLoader.OASISDNA = _previousDna;

        private static ActionContext Action(HttpContext http) => new ActionContext(http, new RouteData(), new ActionDescriptor());

        private static AuthorizationFilterContext Filter(HttpContext http) => new AuthorizationFilterContext(Action(http), new List<IFilterMetadata>());

        private static void UseSecret(string secret) => OASISBootLoader.OASISBootLoader.OASISDNA =
            new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { Security = new SecuritySettings { SecretKey = secret } } };

        private static async Task<(bool Passed, int Status, string Code)> RunJwtAsync(params string[] authorization)
        {
            var http = new DefaultHttpContext();
            http.Response.Body = new MemoryStream();
            if (authorization.Length > 0)
                http.Request.Headers.Authorization = authorization;
            bool passed = false;

            await new JwtMiddleware(_ => { passed = true; return Task.CompletedTask; }).Invoke(http);

            string body = Encoding.UTF8.GetString(((MemoryStream)http.Response.Body).ToArray());
            string code = body.Length == 0 ? null : JsonDocument.Parse(body).RootElement.GetProperty("code").GetString();
            return (passed, http.Response.StatusCode, code);
        }

        [TestMethod]
        public async Task Jwt_LeavesARequestWithoutAuthorizationToTheNextStep()
        {
            Assert.IsTrue((await RunJwtAsync()).Passed);
        }

        [TestMethod]
        public async Task Jwt_RefusesAHeaderThatIsNotOneBearerValue()
        {
            UseSecret(Secret);
            foreach (string[] headers in new[] { new[] { "Basic abc" }, new[] { "Bearer" }, new[] { "Bearer a", "Bearer b" } })
            {
                var reply = await RunJwtAsync(headers);
                Assert.IsFalse(reply.Passed);
                Assert.AreEqual(401, reply.Status);
                Assert.AreEqual("INVALID_AUTHORIZATION_HEADER", reply.Code);
            }
        }

        [TestMethod]
        public async Task Jwt_IsUnavailableWithoutASigningSecret()
        {
            UseSecret("");
            var reply = await RunJwtAsync("Bearer abc");
            Assert.AreEqual(503, reply.Status);
            Assert.AreEqual("ACCESS_VALIDATION_UNAVAILABLE", reply.Code);
        }

        [TestMethod]
        public async Task Jwt_RefusesABadTokenAndASignedTokenWithoutASession()
        {
            UseSecret(Secret);
            var bad = await RunJwtAsync("Bearer not.a.token");
            Assert.AreEqual(401, bad.Status);
            Assert.AreEqual("INVALID_ACCESS_TOKEN", bad.Code);

            var token = new JwtSecurityToken("OASIS", "OASIS", new[] { new Claim("id", Guid.NewGuid().ToString()) },
                expires: DateTime.UtcNow.AddMinutes(5),
                signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.ASCII.GetBytes(Secret)), SecurityAlgorithms.HmacSha256));
            var unbound = await RunJwtAsync("Bearer " + new JwtSecurityTokenHandler().WriteToken(token));
            Assert.IsFalse(unbound.Passed);
            Assert.AreEqual(401, unbound.Status);
            Assert.AreEqual("INVALID_ACCESS_SESSION", unbound.Code);
        }

        private static HttpContext Request(string method, string path, bool anonymousEndpoint = false, bool endpoint = true)
        {
            var http = new DefaultHttpContext();
            http.Request.Method = method;
            http.Request.Path = path;
            if (endpoint)
                http.SetEndpoint(new Endpoint(null, anonymousEndpoint ? new EndpointMetadataCollection(new AllowAnonymousAttribute()) : EndpointMetadataCollection.Empty, "test"));
            return http;
        }

        [TestMethod]
        public void SubscriptionPolicy_MetersSignedInWorkOnly()
        {
            var policy = SubscriptionPolicy.Resolve(Request("POST", "/v1/anything"));
            Assert.AreEqual("api.request", policy.MeterCategory);
            Assert.AreEqual("web10-included-request-v1", policy.PricingCatalogueVersion);
            Assert.IsFalse(policy.UsesGraphQlResponseEnvelope);
            Assert.IsTrue(SubscriptionPolicy.Resolve(Request("POST", "/graphql")).UsesGraphQlResponseEnvelope);

            Assert.IsNull(SubscriptionPolicy.Resolve(Request("GET", "/v1/anything")));
            Assert.IsNull(SubscriptionPolicy.Resolve(Request("POST", "/v1/anything", anonymousEndpoint: true)));
            Assert.IsNull(SubscriptionPolicy.Resolve(Request("POST", "/v1/anything", endpoint: false)));
            foreach (string path in new[] { "/", "/swagger/x", "/health", "/api/health", "/openapi/v1.json", "/favicon.ico" })
                Assert.IsNull(SubscriptionPolicy.Resolve(Request("POST", path)), path);
        }

        [TestMethod]
        public void Authorize_NeedsAnAuthenticatedPrincipalWhoseIdMatchesTheAvatarId()
        {
            Guid id = Guid.NewGuid();
            Assert.AreEqual(401, Authorise(false, id, id.ToString()));
            Assert.AreEqual(401, Authorise(true, Guid.Empty, Guid.Empty.ToString()));
            Assert.AreEqual(401, Authorise(true, id, Guid.NewGuid().ToString()));
            Assert.AreEqual(401, Authorise(true, id, "not-a-guid"));
            Assert.AreEqual(0, Authorise(true, id, id.ToString()));
        }

        /// <summary>The status the filter refuses with, or 0 when it lets the request through.</summary>
        private static int Authorise(bool authenticated, Guid itemId, string claimId)
        {
            var http = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("id", claimId) }, authenticated ? "Test" : null))
            };
            http.Items["AvatarId"] = itemId;
            var context = Filter(http);
            new AuthorizeAttribute().OnAuthorization(context);
            return context.Result == null ? 0 : ((JsonResult)context.Result).StatusCode ?? -1;
        }
    }
}
