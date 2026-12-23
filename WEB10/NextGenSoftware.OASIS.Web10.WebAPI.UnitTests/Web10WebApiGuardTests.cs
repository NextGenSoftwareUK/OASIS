using System;
using System.Collections.Generic;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Web10.WebAPI.Attributes;
using NextGenSoftware.OASIS.Web10.WebAPI.Middleware;

namespace NextGenSoftware.OASIS.Web10.WebAPI.UnitTests
{
    /// <summary>The WEB10 request guards run against real ASP.NET contexts. Signed: Tess (Claude).</summary>
    [TestClass]
    public class Web10WebApiGuardTests
    {
        private static AuthorizationFilterContext Context(HttpContext http) =>
            new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), new List<IFilterMetadata>());

        private static HttpContext Http(Guid? itemId, string claimId, bool authenticated = true)
        {
            var http = new DefaultHttpContext();
            var claims = claimId == null ? new Claim[0] : new[] { new Claim("id", claimId) };
            http.User = new ClaimsPrincipal(authenticated ? new ClaimsIdentity(claims, "jwt") : new ClaimsIdentity(claims));
            if (itemId.HasValue) http.Items["AvatarId"] = itemId.Value;
            return http;
        }

        [TestMethod]
        public void Authorize_AllowsAnAuthenticatedAvatarWhoseClaimMatchesTheValidatedId()
        {
            var id = Guid.NewGuid();
            var context = Context(Http(id, id.ToString()));
            new AuthorizeAttribute().OnAuthorization(context);
            Assert.IsNull(context.Result);
        }

        [TestMethod]
        public void Authorize_RejectsUnauthenticatedMissingMismatchedAndEmptyIdentities()
        {
            var id = Guid.NewGuid();
            foreach (var http in new[]
            {
                Http(id, id.ToString(), authenticated: false),
                Http(null, id.ToString()),
                Http(Guid.Empty, Guid.Empty.ToString()),
                Http(id, Guid.NewGuid().ToString()),
                Http(id, "not-a-guid"),
                Http(id, null),
            })
            {
                var context = Context(http);
                new AuthorizeAttribute().OnAuthorization(context);
                var result = (JsonResult)context.Result;
                Assert.AreEqual(StatusCodes.Status401Unauthorized, result.StatusCode);
            }
        }

        [TestMethod]
        public void SubscriptionPolicy_MetersOrdinaryWritesAndSkipsReadsHealthAndAnonymousRoutes()
        {
            var write = new DefaultHttpContext();
            write.Request.Method = "POST";
            write.Request.Path = "/v1/thing";
            write.SetEndpoint(new Endpoint(_ => System.Threading.Tasks.Task.CompletedTask, new EndpointMetadataCollection(), "test"));
            var policy = SubscriptionPolicy.Resolve(write);
            Assert.AreEqual("api.request", policy.MeterCategory);
            Assert.AreEqual("web10-included-request-v1", policy.PricingCatalogueVersion);
            Assert.IsFalse(policy.UsesGraphQlResponseEnvelope);
            Assert.IsFalse(policy.RequiresProviderMeasurement);

            write.Request.Path = "/graphql";
            Assert.IsTrue(SubscriptionPolicy.Resolve(write).UsesGraphQlResponseEnvelope);

            foreach (var path in new[] { "/health", "/swagger/index.html", "/", "/favicon.ico", "/openapi/v1.json" })
            {
                write.Request.Path = path;
                Assert.IsNull(SubscriptionPolicy.Resolve(write), path);
            }

            var read = new DefaultHttpContext();
            read.Request.Method = "GET";
            read.Request.Path = "/v1/thing";
            read.SetEndpoint(new Endpoint(_ => System.Threading.Tasks.Task.CompletedTask, new EndpointMetadataCollection(), "test"));
            Assert.IsNull(SubscriptionPolicy.Resolve(read));

            var noEndpoint = new DefaultHttpContext();
            noEndpoint.Request.Method = "POST";
            noEndpoint.Request.Path = "/v1/thing";
            Assert.IsNull(SubscriptionPolicy.Resolve(noEndpoint));
        }
    }
}
