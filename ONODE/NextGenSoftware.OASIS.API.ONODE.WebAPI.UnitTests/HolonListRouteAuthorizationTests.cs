using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The holon list routes name the signed-in avatar as the reader, and a read that names no reader is OASIS's own and
/// is not filtered. So none of them may ever answer a caller who is not signed in.
/// </summary>
public class HolonListRouteAuthorizationTests
{
    [Fact]
    public void EveryHolonListRouteRefusesACallerWhoIsNotSignedIn()
    {
        var routes = typeof(DataController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => method.Name is "LoadAllHolons" or "LoadHolonsByMetaData")
            .Where(method => method.GetCustomAttributes<HttpMethodAttribute>().Any())
            .ToList();
        Assert.NotEmpty(routes);

        Assert.All(routes, route =>
        {
            var attributes = route.GetCustomAttributes().Concat(typeof(DataController).GetCustomAttributes()).ToList();
            Assert.Empty(attributes.OfType<IAllowAnonymous>());
            var authorize = attributes.OfType<global::AuthorizeAttribute>().ToList();
            Assert.NotEmpty(authorize);

            var context = new AuthorizationFilterContext(
                new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor { EndpointMetadata = new List<object>() }),
                new List<IFilterMetadata>());
            authorize[0].OnAuthorization(context);

            Assert.Equal(StatusCodes.Status401Unauthorized, Assert.IsType<JsonResult>(context.Result).StatusCode);
        });
    }
}
