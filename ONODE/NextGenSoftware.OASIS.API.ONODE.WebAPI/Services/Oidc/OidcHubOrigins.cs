using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Oidc
{
    /// <summary>
    /// The OASIS sign-in hub origins (OASIS.Security.Oidc.HubOrigins). Only these origins may read /oauth/authorize (and the client
    /// details for the consent screen) from a browser, and only a request from one of them that prefers application/json gets the
    /// JSON answer instead of the 302.
    /// </summary>
    public static class OidcHubOrigins
    {
        /// <summary>The CORS policy the hub endpoints name with [EnableCors]: the hub origins, GET, the Authorization and Accept
        /// headers, and no credentials mode.</summary>
        public const string CorsPolicyName = "OidcHub";

        /// <summary>Registers <see cref="CorsPolicyName"/> from the configured hub origins. With none usable, no origin is allowed.</summary>
        public static void AddPolicy(CorsOptions options, IEnumerable<string> configured)
            => options.AddPolicy(CorsPolicyName, policy => policy.WithOrigins(Usable(configured)).WithMethods("GET").WithHeaders("Authorization", "Accept"));

        /// <summary>The configured origins that are usable (see <see cref="IsUsableOrigin"/>), without duplicates.</summary>
        public static string[] Usable(IEnumerable<string> configured)
            => (configured ?? Enumerable.Empty<string>()).Where(IsUsableOrigin).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        /// <summary>True for an exact origin: scheme, host and optional port with nothing after it (no path, trailing slash, query,
        /// fragment or user info), https, or http on a loopback host.</summary>
        public static bool IsUsableOrigin(string origin)
        {
            if (string.IsNullOrWhiteSpace(origin) || !Uri.TryCreate(origin, UriKind.Absolute, out var uri) || !string.IsNullOrEmpty(uri.UserInfo))
                return false;
            if (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
                return false;
            return string.Equals(origin, uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>True when the request's Origin header is exactly one of the usable hub origins.</summary>
        public static bool IsHubOrigin(OidcSettings settings, StringValues origin)
            => origin.Count == 1 && !string.IsNullOrEmpty(origin[0]) &&
               Usable(settings?.HubOrigins).Contains(origin[0], StringComparer.OrdinalIgnoreCase);

        /// <summary>True when the Accept header, parsed, prefers application/json: it lists application/json with q above 0 and no
        /// other media type (wildcards included) with a higher q. A header that does not parse prefers nothing.</summary>
        public static bool PrefersJson(StringValues accept)
        {
            if (StringValues.IsNullOrEmpty(accept) || !MediaTypeHeaderValue.TryParseList(accept, out var types))
                return false;
            double json = -1, other = 0;
            foreach (var type in types)
            {
                var quality = type.Quality ?? 1.0;
                if (type.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase))
                    json = Math.Max(json, quality);
                else
                    other = Math.Max(other, quality);
            }
            return json > 0 && json >= other;
        }

        /// <summary>The problems with the configured hub origins (empty when they are all usable). WEB4 logs them at startup.</summary>
        public static IReadOnlyList<string> Validate(OidcSettings settings)
            => (settings?.HubOrigins ?? new List<string>()).Where(origin => !IsUsableOrigin(origin))
                .Select(origin => $"Hub origin '{origin}' is never allowed. It must be an exact origin such as https://signin.example.com " +
                                  "(https, or http on localhost; no path, trailing slash, query or fragment).")
                .ToList();
    }
}
