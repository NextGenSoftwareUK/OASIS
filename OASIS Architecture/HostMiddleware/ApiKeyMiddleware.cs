#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace NextGenSoftware.OASIS.API.HostMiddleware
{
    /// <summary>
    /// The API key gate of every OASIS host (WEB4 to WEB10 and STAR). One source file, compiled into each host as a
    /// linked item. It does nothing unless OASIS DNA sets Security.RequireApiKey and a key is configured: the
    /// OASIS_API_KEY environment variable, else Security.ApiKey. Then every request outside the public paths must
    /// carry that key in the X-OASIS-API-Key header, or it is answered 401.
    /// </summary>
    internal sealed class ApiKeyMiddleware
    {
        internal const string HeaderName = "X-OASIS-API-Key";
        internal const string KeyEnvironmentVariable = "OASIS_API_KEY";

        /// <summary>
        /// Paths every host serves without a key: the account routes (AvatarAuthController, api/avatar) a caller uses
        /// before it has a key or a session, health, Swagger and WebSockets. A host adds its own through <see cref="Use"/>.
        /// </summary>
        internal static readonly string[] SharedPublicPaths =
        {
            "/api/avatar/register",
            "/api/avatar/authenticate",
            "/api/avatar/verify-email",
            "/api/avatar/forgot-password",
            "/api/avatar/validate-reset-token",
            "/api/avatar/reset-password",
            "/health",
            "/swagger",
            // A whole segment: "/ws/" never matched /ws/onode, because a segment match needs a "/" right after the prefix.
            "/ws"
        };

        private readonly RequestDelegate _next;
        private readonly string[] _publicPaths;

        private ApiKeyMiddleware(RequestDelegate next, string[]? hostPublicPaths)
        {
            _next = next;
            _publicPaths = SharedPublicPaths.Concat(hostPublicPaths ?? Array.Empty<string>()).ToArray();
        }

        /// <summary>Adds the gate to a host's pipeline. hostPublicPaths are the host's own keyless paths, on top of <see cref="SharedPublicPaths"/>.</summary>
        internal static IApplicationBuilder Use(IApplicationBuilder app, params string[] hostPublicPaths)
            => app.Use(next => new ApiKeyMiddleware(next, hostPublicPaths).InvokeAsync);

        /// <summary>True for a path under one of the paths (whole segments, any case), which never needs the key.</summary>
        internal static bool IsUnderAny(PathString path, IEnumerable<string> paths)
        {
            foreach (string exempt in paths)
                if (path.StartsWithSegments(exempt, StringComparison.OrdinalIgnoreCase))
                    return true;

            return false;
        }

        /// <summary>
        /// True when the request carries exactly one key header equal to the required key. The bytes are compared in
        /// time that does not depend on where they differ, so response timing does not reveal how much of a guess matched.
        /// </summary>
        internal static bool ProvidedKeyMatches(IHeaderDictionary headers, string requiredKey)
        {
            if (!headers.TryGetValue(HeaderName, out StringValues provided) || provided.Count != 1 || provided[0] is not string key)
                return false;

            return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(requiredKey));
        }

        /// <summary>The key requests must carry, or null when the gate is off (DNA not loaded, RequireApiKey false or no key configured).</summary>
        internal static string? RequiredKey()
        {
            var security = global::NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.Security;
            if (security == null || !security.RequireApiKey)
                return null;

            // The environment variable wins, so the key can be injected as a Railway secret.
            string? key = Environment.GetEnvironmentVariable(KeyEnvironmentVariable);
            if (string.IsNullOrWhiteSpace(key))
                key = security.ApiKey;

            return string.IsNullOrWhiteSpace(key) ? null : key;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            string? requiredKey = RequiredKey();

            if (requiredKey == null || IsUnderAny(context.Request.Path, _publicPaths) || ProvidedKeyMatches(context.Request.Headers, requiredKey))
            {
                await _next(context);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(
                "{\"IsError\":true,\"Message\":\"Unauthorized: missing or invalid API key. " +
                "Include the X-OASIS-API-Key header with a valid key.\"}");
        }
    }
}
