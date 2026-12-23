using NextGenSoftware.OASIS.API.HostMiddleware;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware
{
    /// <summary>
    /// What WEB4 serves without the API key when the gate is on, beyond the shared account routes and Swagger. Each route
    /// here is called by something that cannot hold the OASIS API key, and proves itself another way.
    /// </summary>
    internal static class Web4ApiKeyGatePaths
    {
        internal static readonly ApiKeyGatePaths Paths = new ApiKeyGatePaths(
            // HealthController; Railway (railway.json) and the Docker HEALTHCHECK probe it.
            healthPath: "/api/health",
            keylessPaths: new[]
            {
                // Stripe webhooks: Stripe signs each event (Stripe-Signature), it cannot send our key.
                "/api/subscription/webhooks/stripe",
                "/api/oland/webhooks/stripe",
                // OLAND checkout: the browser returns here from Stripe, and marketplaces read the NFT metadata.
                "/api/oland/checkout-return",
                "/api/oland/nft-metadata",
                // OpenID Connect provider: relying parties and browsers use the discovery document, keys, the authorize
                // redirect, the token exchange (client credentials or PKCE) and userinfo (access token).
                "/.well-known/openid-configuration",
                "/oauth/jwks",
                "/oauth/authorize",
                "/oauth/token",
                "/oauth/userinfo"
            },
            // ONODE peers sign in with a JWT subprotocol and messaging with a one-time ticket; a browser handshake cannot
            // carry a header.
            webSocketPaths: new[] { "/ws/onode", "/ws/messaging" });
    }
}
