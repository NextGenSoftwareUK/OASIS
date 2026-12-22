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
    /// What one host serves without the API key, on top of <see cref="ApiKeyMiddleware.SharedPublicPaths"/>: its health
    /// path (the path its deploy health checks probe), its own keyless routes, and the WebSocket endpoints that sign the
    /// caller in themselves. Paths match whole segments in any case, so "/oauth/token" covers "/oauth/token" and
    /// "/OAuth/Token/x" but not "/oauth/tokens".
    /// </summary>
    internal sealed class ApiKeyGatePaths
    {
        /// <param name="healthPath">The one path the host's deploy health checks probe (Railway and the Docker HEALTHCHECK).</param>
        /// <param name="keylessPaths">Routes that must answer without the key: webhooks signed by their sender, browser
        /// redirects and discovery documents that cannot carry a header.</param>
        /// <param name="webSocketPaths">WebSocket endpoints that authenticate in the handshake (a browser cannot send a
        /// header there). They are keyless only for a WebSocket upgrade; any other request to them needs the key.</param>
        internal ApiKeyGatePaths(string healthPath, string[]? keylessPaths = null, string[]? webSocketPaths = null)
        {
            HealthPath = Checked(healthPath, nameof(healthPath));
            KeylessPaths = (keylessPaths ?? Array.Empty<string>()).Select(path => Checked(path, nameof(keylessPaths))).ToArray();
            WebSocketPaths = (webSocketPaths ?? Array.Empty<string>()).Select(path => Checked(path, nameof(webSocketPaths))).ToArray();
        }

        internal string HealthPath { get; }

        internal IReadOnlyList<string> KeylessPaths { get; }

        internal IReadOnlyList<string> WebSocketPaths { get; }

        /// <summary>True when a request to this path needs no key on this host.</summary>
        internal bool IsKeyless(PathString path, bool isWebSocketUpgrade)
            => ApiKeyMiddleware.IsUnderAny(path, ApiKeyMiddleware.SharedPublicPaths)
               || ApiKeyMiddleware.IsUnderAny(path, new[] { HealthPath })
               || ApiKeyMiddleware.IsUnderAny(path, KeylessPaths)
               || (isWebSocketUpgrade && ApiKeyMiddleware.IsUnderAny(path, WebSocketPaths));

        private static string Checked(string path, string parameter)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Length < 2 || path[0] != '/' || path.Trim() != path)
                throw new ArgumentException($"A keyless path is a rooted path such as \"/health\", not \"{path}\".", parameter);

            return path;
        }
    }

    /// <summary>
    /// The API key gate of every OASIS host (WEB4 to WEB10 and STAR). One source file, compiled into each host as a
    /// linked item. It does nothing unless OASIS DNA sets Security.RequireApiKey and a key is configured: the
    /// OASIS_API_KEY environment variable, else Security.ApiKey. Then every request outside the keyless paths (the shared
    /// account routes and Swagger, plus the host's own <see cref="ApiKeyGatePaths"/>) must carry that key in the
    /// X-OASIS-API-Key header, or it is answered 401.
    /// </summary>
    internal sealed class ApiKeyMiddleware
    {
        internal const string HeaderName = "X-OASIS-API-Key";
        internal const string KeyEnvironmentVariable = "OASIS_API_KEY";
        internal const string RefusalMessage = "Unauthorized: missing or invalid API key. Include the X-OASIS-API-Key header with a valid key.";

        /// <summary>
        /// Paths every host serves without a key: the account routes (AvatarAuthController, api/avatar) a caller uses
        /// before it has a key or a session, and Swagger. Health and sockets differ per host, so each host names its own
        /// through <see cref="ApiKeyGatePaths"/>.
        /// </summary>
        internal static readonly string[] SharedPublicPaths =
        {
            "/api/avatar/register",
            "/api/avatar/authenticate",
            "/api/avatar/verify-email",
            "/api/avatar/forgot-password",
            "/api/avatar/validate-reset-token",
            "/api/avatar/reset-password",
            "/swagger"
        };

        private readonly RequestDelegate _next;
        private readonly ApiKeyGatePaths _paths;

        private ApiKeyMiddleware(RequestDelegate next, ApiKeyGatePaths paths)
        {
            _next = next;
            _paths = paths;
        }

        /// <summary>Adds the gate to a host's pipeline with the host's own keyless paths.</summary>
        internal static IApplicationBuilder Use(IApplicationBuilder app, ApiKeyGatePaths hostPaths)
        {
            if (hostPaths == null)
                throw new ArgumentNullException(nameof(hostPaths), "Every host names its health path and keyless routes.");

            // Fail at start-up when the gate is required but has no key, not at the first request.
            RequiredKey();

            return app.Use(next => new ApiKeyMiddleware(next, hostPaths).InvokeAsync);
        }

        /// <summary>True for a path under one of the paths (whole segments, any case).</summary>
        internal static bool IsUnderAny(PathString path, IEnumerable<string> paths)
        {
            foreach (string exempt in paths)
                if (path.StartsWithSegments(exempt, StringComparison.OrdinalIgnoreCase))
                    return true;

            return false;
        }

        /// <summary>
        /// True for a WebSocket handshake, read from the request itself: an HTTP/1.1 GET asking to upgrade to "websocket",
        /// or an HTTP/2 extended CONNECT for the "websocket" protocol. The request is read directly because the gate can run
        /// before UseWebSockets, which is what adds the WebSocket feature to the request.
        /// </summary>
        internal static bool IsWebSocketUpgrade(HttpRequest request)
        {
            if (HttpMethods.IsGet(request.Method))
                return HasToken(request.Headers.Connection, "upgrade") && HasToken(request.Headers.Upgrade, "websocket");

            if (HttpMethods.IsConnect(request.Method))
                return string.Equals(request.HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpExtendedConnectFeature>()?.Protocol,
                    "websocket", StringComparison.OrdinalIgnoreCase);

            return false;
        }

        private static bool HasToken(StringValues header, string token)
        {
            foreach (string? value in header)
                if (value != null)
                    foreach (string part in value.Split(','))
                        if (string.Equals(part.Trim(), token, StringComparison.OrdinalIgnoreCase))
                            return true;

            return false;
        }

        /// <summary>
        /// The digest the keys are compared by. Both sides are hashed first, so the compare always runs over 32 bytes:
        /// neither where a guess differs nor how long the key is shows in the time it takes.
        /// </summary>
        internal static byte[] KeyDigest(string key) => SHA256.HashData(Encoding.UTF8.GetBytes(key ?? string.Empty));

        /// <summary>True when the request carries exactly one key header equal to the required key.</summary>
        internal static bool ProvidedKeyMatches(IHeaderDictionary headers, string requiredKey)
        {
            if (!headers.TryGetValue(HeaderName, out StringValues provided) || provided.Count != 1 || provided[0] is not string key)
                return false;

            return CryptographicOperations.FixedTimeEquals(KeyDigest(key), KeyDigest(requiredKey));
        }

        /// <summary>
        /// The key requests must carry, or null when the gate is off (DNA not loaded or RequireApiKey false). When RequireApiKey
        /// is true and no key is set the gate must not open: it throws, so a missing key stops the host at start-up and answers
        /// 500 (never "allowed") if it ever shows later.
        /// </summary>
        internal static string? RequiredKey()
        {
            var security = global::NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.Security;
            if (security == null || !security.RequireApiKey)
                return null;

            // The environment variable wins, so the key can be injected as a Railway secret.
            string? key = Environment.GetEnvironmentVariable(KeyEnvironmentVariable);
            if (string.IsNullOrWhiteSpace(key))
                key = security.ApiKey;

            if (string.IsNullOrWhiteSpace(key))
                throw new InvalidOperationException($"Security.RequireApiKey is true but neither {KeyEnvironmentVariable} nor Security.ApiKey is set.");

            return key;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            string? requiredKey = RequiredKey();

            if (requiredKey == null
                || _paths.IsKeyless(context.Request.Path, IsWebSocketUpgrade(context.Request))
                || ProvidedKeyMatches(context.Request.Headers, requiredKey))
            {
                await _next(context);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("{\"IsError\":true,\"Message\":\"" + RefusalMessage + "\"}");
        }
    }
}
