using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware
{
    /// <summary>
    /// Adds baseline HTTP security headers to every API response. The hosted APIs previously sent none
    /// (no HSTS, nosniff or frame protection), found in the 2026-12-04 security audit.
    /// HSTS is only sent on HTTPS requests (Railway's forwarded scheme is applied before this runs).
    /// </summary>
    public sealed class SecurityHeadersMiddleware
    {
        private readonly RequestDelegate _next;

        public SecurityHeadersMiddleware(RequestDelegate next) => _next = next;

        public Task InvokeAsync(HttpContext context)
        {
            context.Response.OnStarting(() =>
            {
                Apply(context);
                return Task.CompletedTask;
            });
            return _next(context);
        }

        public static void Apply(HttpContext context)
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            if (!headers.ContainsKey("Content-Security-Policy") && !context.Request.Path.StartsWithSegments("/swagger"))
                headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
            if (context.Request.IsHttps)
                headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
        }
    }
}
