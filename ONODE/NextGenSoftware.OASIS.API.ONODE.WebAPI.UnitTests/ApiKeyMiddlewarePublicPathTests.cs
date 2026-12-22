using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using NextGenSoftware.OASIS.API.HostMiddleware;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The API key exemptions for account routes must name the routes AvatarAuthController really serves, so a caller can
/// register, sign in, verify an email and reset a password before it has a key, and nothing else under api/avatar is exempt.
/// WEB4's own keyless paths (health, Stripe webhooks, OLAND checkout, OpenID Connect) name real routes too, and its
/// WebSocket endpoints are keyless only for an upgrade.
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

    // Every WEB4 keyless path and the health path name routes the WEB4 controllers really serve, so nothing else is
    // exempt by accident and a renamed route cannot leave a stale exemption behind.
    [Fact]
    public void EveryWeb4KeylessPathNamesARealRoute()
    {
        var routes = Web4Routes();
        foreach (string path in Web4ApiKeyGatePaths.Paths.KeylessPaths.Append(Web4ApiKeyGatePaths.Paths.HealthPath))
            Assert.True(routes.Any(route => IsSegmentPrefix(path, route)), $"{path} is keyless on WEB4 but no WEB4 controller serves it");
    }

    [Theory]
    [InlineData("/api/avatar/authenticate-token/abc")]
    [InlineData("/api/avatar/forgot-passwordx")]
    [InlineData("/api/avatar/forgotpassword")]
    [InlineData("/api/avatar/resetpassword")]
    [InlineData("/api/avatar/update-by-id/00000000-0000-0000-0000-000000000000")]
    [InlineData("/api/avatar")]
    [InlineData("/api/data/load-holon")]
    [InlineData("/health")]
    [InlineData("/api/healthx")]
    [InlineData("/oauth/tokens")]
    [InlineData("/oauth")]
    [InlineData("/api/oland/webhooks/stripex")]
    [InlineData("/api/oland/load-all-olands")]
    [InlineData("/api/subscription/webhooks")]
    [InlineData("/ws")]
    [InlineData("/wsx")]
    [InlineData("/ws/onode")]
    [InlineData("/ws/messaging")]
    [InlineData("/api/ws/onode")]
    public void OtherPathsStillNeedTheKey(string path)
        => Assert.False(Web4ApiKeyGatePaths.Paths.IsKeyless(new PathString(path), isWebSocketUpgrade: false), path);

    [Theory]
    [InlineData("/api/health")]
    [InlineData("/api/health/health")]
    [InlineData("/API/HEALTH")]
    [InlineData("/api/subscription/webhooks/stripe")]
    [InlineData("/api/oland/webhooks/stripe")]
    [InlineData("/api/oland/checkout-return")]
    [InlineData("/api/oland/nft-metadata/order-1")]
    [InlineData("/.well-known/openid-configuration")]
    [InlineData("/oauth/jwks")]
    [InlineData("/oauth/authorize")]
    [InlineData("/OAuth/Token")]
    [InlineData("/oauth/userinfo")]
    [InlineData("/swagger/index.html")]
    public void TheWeb4KeylessRoutesNeedNoKey(string path)
        => Assert.True(Web4ApiKeyGatePaths.Paths.IsKeyless(new PathString(path), isWebSocketUpgrade: false), path);

    // Browsers cannot add a header to a WebSocket handshake; these endpoints authenticate with a JWT subprotocol or a
    // one-time ticket instead. Only the handshake itself is keyless.
    [Theory]
    [InlineData("/ws/onode")]
    [InlineData("/ws/messaging")]
    [InlineData("/WS/ONODE")]
    public void WebSocketPathsNeedNoKeyOnlyForAnUpgrade(string path)
    {
        Assert.True(Web4ApiKeyGatePaths.Paths.IsKeyless(new PathString(path), isWebSocketUpgrade: true), path);
        Assert.False(Web4ApiKeyGatePaths.Paths.IsKeyless(new PathString(path), isWebSocketUpgrade: false), path);
    }

    [Theory]
    [InlineData("/ws")]
    [InlineData("/api/data/load-holon")]
    public void AnUpgradeToAnyOtherPathStillNeedsTheKey(string path)
        => Assert.False(Web4ApiKeyGatePaths.Paths.IsKeyless(new PathString(path), isWebSocketUpgrade: true), path);

    private static bool IsPublic(string path) => ApiKeyMiddleware.IsUnderAny(new PathString(path), ApiKeyMiddleware.SharedPublicPaths);

    // True when the route (which may end in {parameters}) is the path or lies under it, whole segments, any case.
    private static bool IsSegmentPrefix(string path, string route)
    {
        string[] pathSegments = path.Trim('/').Split('/');
        string[] routeSegments = route.Trim('/').Split('/');
        if (routeSegments.Length < pathSegments.Length)
            return false;

        for (int i = 0; i < pathSegments.Length; i++)
            if (!routeSegments[i].Equals(pathSegments[i], StringComparison.OrdinalIgnoreCase)
                && !(routeSegments[i].StartsWith('{') && routeSegments[i].EndsWith('}')))
                return false;

        return true;
    }

    // Every route template the WEB4 controllers declare: the controller's [Route] prefix (with [controller] filled in)
    // joined to each action's [HttpX] or [Route] template; an action template starting with "/" or "~/" stands alone.
    private static List<string> Web4Routes()
    {
        var routes = new List<string>();
        foreach (Type controller in typeof(AvatarAuthController).Assembly.GetTypes()
                     .Where(type => type.IsClass && !type.IsAbstract && typeof(ControllerBase).IsAssignableFrom(type)))
        {
            string name = controller.Name.EndsWith("Controller", StringComparison.Ordinal) ? controller.Name[..^"Controller".Length] : controller.Name;
            var prefixes = controller.GetCustomAttributes<RouteAttribute>(inherit: true).Select(attribute => attribute.Template.Replace("[controller]", name)).ToList();
            if (prefixes.Count == 0)
                prefixes.Add(string.Empty);

            foreach (MethodInfo action in controller.GetMethods(BindingFlags.Instance | BindingFlags.Public))
            {
                var templates = action.GetCustomAttributes<HttpMethodAttribute>().Select(attribute => attribute.Template)
                    .Concat(action.GetCustomAttributes<RouteAttribute>().Select(attribute => (string?)attribute.Template))
                    .ToList();
                if (templates.Count == 0)
                    continue;

                foreach (string? template in templates)
                    foreach (string prefix in prefixes)
                        routes.Add(template != null && (template.StartsWith('/') || template.StartsWith("~/", StringComparison.Ordinal))
                            ? "/" + template.TrimStart('~').Trim('/')
                            : "/" + string.Join("/", new[] { prefix.Trim('/'), (template ?? string.Empty).Trim('/') }.Where(part => part.Length > 0)));
            }
        }

        return routes;
    }
}
