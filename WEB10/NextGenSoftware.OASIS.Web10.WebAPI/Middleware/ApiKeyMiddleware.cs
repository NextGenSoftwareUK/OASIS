using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace NextGenSoftware.OASIS.Web10.WebAPI.Middleware
{
    public class ApiKeyMiddleware
    {
        private const string ApiKeyHeader = "X-OASIS-API-Key";

        private static readonly string[] PublicPaths =
        {
            // The WEB4 account routes (AvatarAuthController, api/avatar) a caller uses before it has a key or a session.
            "/api/avatar/register",
            "/api/avatar/authenticate",
            "/api/avatar/verify-email",
            "/api/avatar/forgot-password",
            "/api/avatar/validate-reset-token",
            "/api/avatar/reset-password",
            "/health",
            "/swagger",
            "/ws/"
        };

        private readonly RequestDelegate _next;

        public ApiKeyMiddleware(RequestDelegate next) => _next = next;

        /// <summary>True for a path under one of <see cref="PublicPaths"/> (whole segments, any case), which never needs the key.</summary>
        internal static bool IsPublicPath(PathString path)
        {
            foreach (var exempt in PublicPaths)
                if (path.StartsWithSegments(exempt, StringComparison.OrdinalIgnoreCase))
                    return true;

            return false;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            var security = OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.Security;

            if (security == null || !security.RequireApiKey)
            {
                await _next(context);
                return;
            }

            var requiredKey = Environment.GetEnvironmentVariable("OASIS_API_KEY");
            if (string.IsNullOrWhiteSpace(requiredKey))
                requiredKey = security.ApiKey;

            if (string.IsNullOrWhiteSpace(requiredKey))
            {
                await _next(context);
                return;
            }

            if (IsPublicPath(context.Request.Path))
            {
                await _next(context);
                return;
            }

            if (!context.Request.Headers.TryGetValue(ApiKeyHeader, out var provided)
                || !string.Equals(provided, requiredKey, StringComparison.Ordinal))
            {
                context.Response.StatusCode = 401;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(
                    "{\"IsError\":true,\"Message\":\"Unauthorized: missing or invalid API key. " +
                    "Include the X-OASIS-API-Key header with a valid key.\"}");
                return;
            }

            await _next(context);
        }
    }
}
