using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using NextGenSoftware.OASIS.API.HostMiddleware;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The API key exemptions for account routes must name the routes AvatarAuthController really serves, so a caller can
/// register, sign in, verify an email and reset a password before it has a key, and nothing else under api/avatar is exempt.
/// </summary>
public class ApiKeyMiddlewarePublicPathTests
{
    private static readonly string[] KeylessAccountActions =
        { "register", "authenticate", "verify-email", "forgot-password", "validate-reset-token", "reset-password" };

    private static List<string> AvatarAuthRoutes()
    {
        string prefix = typeof(AvatarAuthController).GetCustomAttribute<RouteAttribute>()!.Template.Trim('/');
        return typeof(AvatarAuthController).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .SelectMany(method => method.GetCustomAttributes<HttpMethodAttribute>())
            .Where(attribute => attribute.Template != null)
            .Select(attribute => "/" + prefix + "/" + attribute.Template!.Trim('/'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    [Fact]
    public void EveryKeylessAccountActionIsARealRouteAndIsExempt()
    {
        var routes = AvatarAuthRoutes();

        foreach (string action in KeylessAccountActions)
        {
            string path = "/api/avatar/" + action;
            Assert.Contains(path, routes, StringComparer.OrdinalIgnoreCase);
            Assert.True(IsPublic(path), path);
            Assert.True(IsPublic(path.ToUpperInvariant()), path.ToUpperInvariant());
        }

        // The provider-pinned variants of the same actions are exempt too.
        foreach (string route in routes.Where(r => KeylessAccountActions.Any(a => r.StartsWith("/api/avatar/" + a + "/", StringComparison.OrdinalIgnoreCase))))
            Assert.True(IsPublic(route), route);
    }

    [Fact]
    public void EveryExemptAccountPathNamesARealRoute()
    {
        var routes = AvatarAuthRoutes();
        foreach (string path in ApiKeyMiddleware.SharedPublicPaths.Where(p => p.StartsWith("/api/avatar/", StringComparison.OrdinalIgnoreCase)))
            Assert.True(routes.Any(route => route.Equals(path, StringComparison.OrdinalIgnoreCase)), $"{path} is exempt but AvatarAuthController has no such route");
    }

    [Theory]
    [InlineData("/api/avatar/authenticate-token/abc")]
    [InlineData("/api/avatar/forgot-passwordx")]
    [InlineData("/api/avatar/forgotpassword")]
    [InlineData("/api/avatar/resetpassword")]
    [InlineData("/api/avatar/update-by-id/00000000-0000-0000-0000-000000000000")]
    [InlineData("/api/avatar")]
    [InlineData("/api/data/load-holon")]
    [InlineData("/wsx")]
    [InlineData("/api/ws/onode")]
    public void OtherPathsStillNeedTheKey(string path)
        => Assert.False(IsPublic(path), path);

    // Browsers cannot add a header to a WebSocket handshake; these endpoints authenticate with a session or a ticket instead.
    [Theory]
    [InlineData("/ws")]
    [InlineData("/ws/onode")]
    [InlineData("/ws/messaging")]
    [InlineData("/WS/ONODE")]
    public void WebSocketPathsNeedNoKey(string path)
        => Assert.True(IsPublic(path), path);

    private static bool IsPublic(string path) => ApiKeyMiddleware.IsUnderAny(new PathString(path), ApiKeyMiddleware.SharedPublicPaths);
}
