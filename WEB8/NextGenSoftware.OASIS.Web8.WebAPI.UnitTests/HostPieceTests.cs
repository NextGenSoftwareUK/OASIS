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
using NextGenSoftware.OASIS.Web8.WebAPI.Middleware;
using NextGenSoftware.OASIS.WebHost;
using NextGenSoftware.OASIS.Web8.WebAPI.Controllers;
using NextGenSoftware.OASIS.Web8.Core.Enums;
using NextGenSoftware.OASIS.Web8.Core.Models;
using AuthorizeAttribute = NextGenSoftware.OASIS.Web8.WebAPI.Attributes.AuthorizeAttribute;

namespace NextGenSoftware.OASIS.Web8.WebAPI.UnitTests
{
    /// <summary>The WEB8 host's own middleware and filters, run directly. Signed: Tess (Claude).</summary>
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
            Assert.AreEqual("web8-included-request-v1", policy.PricingCatalogueVersion);
            Assert.IsFalse(policy.UsesGraphQlResponseEnvelope);
            Assert.IsTrue(SubscriptionPolicy.Resolve(Request("POST", "/graphql")).UsesGraphQlResponseEnvelope);

            Assert.IsNull(SubscriptionPolicy.Resolve(Request("GET", "/v1/anything")));
            Assert.IsNull(SubscriptionPolicy.Resolve(Request("POST", "/v1/anything", anonymousEndpoint: true)));
            Assert.IsNull(SubscriptionPolicy.Resolve(Request("POST", "/v1/anything", endpoint: false)));
            foreach (string path in new[] { "/", "/swagger/x", "/health", "/api/health", "/openapi/v1.json", "/favicon.ico" })
                Assert.IsNull(SubscriptionPolicy.Resolve(Request("POST", path)), path);
        }

        [TestMethod]
        public void Authorize_RefusesARequestWithoutAnAvatar_AndAllowsOneWithIt()
        {
            var refused = Filter(new DefaultHttpContext());
            new AuthorizeAttribute().OnAuthorization(refused);
            Assert.AreEqual(401, ((JsonResult)refused.Result).StatusCode);

            var http = new DefaultHttpContext();
            http.Items["Avatar"] = new Avatar { Id = Guid.NewGuid() };
            var allowed = Filter(http);
            new AuthorizeAttribute().OnAuthorization(allowed);
            Assert.IsNull(allowed.Result);
        }

        [DataTestMethod]
        [DataRow(true, 400, "The request is not valid.")]
        [DataRow(false, 500, "The request could not be processed.")]
        public void ExceptionFilter_ReturnsAFixedMessageWithoutTheExceptionDetail(bool badInput, int status, string message)
        {
            var context = new ExceptionContext(Action(new DefaultHttpContext()), new List<IFilterMetadata>())
            {
                Exception = badInput ? new ArgumentException("secret detail") : new InvalidOperationException("secret detail")
            };

            new Web8ExceptionFilter().OnException(context);

            var reply = (ObjectResult)context.Result;
            Assert.AreEqual(status, reply.StatusCode);
            Assert.AreEqual(message, ((OASISResult<object>)reply.Value).Message);
            Assert.IsTrue(context.ExceptionHandled);
        }

        [TestMethod]
        public void ProtocolBridgeGrpc_RefusesAMissingMessageAsInvalid()
        {
            var reply = new NextGenSoftware.OASIS.Web8.WebAPI.GrpcServices.ProtocolBridgeGrpcService()
                .TranslateOutbound(new NextGenSoftware.OASIS.Web8.WebAPI.Grpc.TranslateOutboundRequest { TargetFormat = "Json" }, null).Result;

            Assert.IsTrue(reply.IsError);
            Assert.AreEqual("The request is not valid.", reply.Message);
        }

        [TestMethod]
        public void ProtocolBridgeController_TranslatesBothWays()
        {
            var controller = new ProtocolBridgeController();
            Guid source = Guid.NewGuid(), destination = Guid.NewGuid();

            var inbound = (MeshMessage)((OkObjectResult)controller.TranslateInbound(BridgeFormat.PlainText, source, destination, "hello")).Value;

            Assert.AreEqual(source, inbound.SourceNodeId);
            Assert.AreEqual(destination, inbound.DestinationNodeId);
            Assert.AreEqual("hello", ((OkObjectResult)controller.TranslateOutbound(BridgeFormat.PlainText, inbound)).Value);
        }
    }
}
