using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.Web10.WebAPI.IntegrationTests
{
    /// <summary>
    /// Test-only stand-in for a validated bearer token: when a request carries <see cref="Header"/>, it gets exactly what the
    /// host's JWT middleware stores for a signed-in avatar (the authenticated principal with its id claim, Items["Avatar"] and
    /// Items["AvatarId"]). Requests without it stay anonymous. It runs first in the pipeline; the JWT middleware leaves a
    /// request without an Authorization header untouched.
    /// </summary>
    internal sealed class SignedInTestCaller : IStartupFilter
    {
        public const string Header = "X-Test-Signed-In-Avatar";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                if (Guid.TryParse(context.Request.Headers[Header].ToString(), out Guid id))
                {
                    Avatar avatar = new Avatar { Id = id, Username = "caller-" + id.ToString("N").Substring(0, 8), AvatarType = new EnumValue<AvatarType>(AvatarType.User) };
                    context.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("id", id.ToString()) }, "Test"));
                    context.Items["Avatar"] = avatar;
                    context.Items["AvatarId"] = id;
                }

                await nextMiddleware();
            });

            next(app);
        };
    }
}
