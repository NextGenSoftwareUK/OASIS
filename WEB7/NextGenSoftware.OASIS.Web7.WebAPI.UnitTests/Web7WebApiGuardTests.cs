using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Web7.WebAPI.Attributes;
using NextGenSoftware.OASIS.Web7.WebAPI.Middleware;

namespace NextGenSoftware.OASIS.Web7.WebAPI.UnitTests
{
    /// <summary>The WEB7 request guards run against real ASP.NET contexts. Signed: Tess (Claude).</summary>
    [TestClass]
    public class Web7WebApiGuardTests
    {
        private static AuthorizationFilterContext Context(HttpContext http) =>
            new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), new List<IFilterMetadata>());

        [TestMethod]
        public void Authorize_AllowsARequestCarryingTheValidatedAvatar()
        {
            var http = new DefaultHttpContext();
            http.Items["Avatar"] = new NextGenSoftware.OASIS.API.Core.Holons.Avatar();
            var context = Context(http);
            new AuthorizeAttribute().OnAuthorization(context);
            Assert.IsNull(context.Result);
        }

        [TestMethod]
        public void Authorize_RejectsARequestWithoutAnAvatar()
        {
            var http = new DefaultHttpContext();
            http.Items["Avatar"] = "not an avatar";
            foreach (var candidate in new[] { new DefaultHttpContext(), http })
            {
                var context = Context(candidate);
                new AuthorizeAttribute().OnAuthorization(context);
                Assert.AreEqual(StatusCodes.Status401Unauthorized, ((JsonResult)context.Result).StatusCode);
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
            Assert.AreEqual("web7-included-request-v1", policy.PricingCatalogueVersion);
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
