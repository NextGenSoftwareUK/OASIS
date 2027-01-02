using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Security
{
    /// <summary>
    /// Authorization policy for the GraphQL and gRPC surfaces, whose resolvers perform no caller or ownership
    /// checks of their own. Operations require a Wizard avatar by default. Exact exceptions allow anonymous
    /// account operations and caller-bound operations for authenticated avatars.
    /// </summary>
    public static class ApiSurfaceAuthorization
    {
        public static readonly IReadOnlySet<string> PublicGraphQLRootFields = new HashSet<string>(StringComparer.Ordinal)
        {
            "register", "authenticate", "authenticateMfa", "verifyEmail", "forgotPassword", "resetPassword"
        };

        public static readonly IReadOnlySet<string> PublicGrpcMethods = new HashSet<string>(StringComparer.Ordinal)
        {
            "/oasis.web4.AvatarService/Register",
            "/oasis.web4.AvatarService/Authenticate"
        };

        internal static readonly IReadOnlySet<string> AvatarGraphQLRootFields = new HashSet<string>(StringComparer.Ordinal)
        {
            "placesNearby", "placesPresence", "placesVisits", "observePlace", "updateAvatar"
        };

        internal static readonly IReadOnlySet<string> AvatarGrpcMethods = new HashSet<string>(StringComparer.Ordinal)
        {
            "/oasis.web4.PlacesService/Nearby",
            "/oasis.web4.PlacesService/Presence",
            "/oasis.web4.PlacesService/Visits",
            "/oasis.web4.PlacesService/Observe"
        };

        /// <summary>Hand-written minting operations: open to a Wizard or an active paid plan (NftMintPermission).</summary>
        internal static readonly IReadOnlySet<string> NftMintGraphQLRootFields = new HashSet<string>(StringComparer.Ordinal)
        {
            "mintWeb4Nft", "mintSolanaNft"
        };

        internal static readonly IReadOnlySet<string> NftMintGrpcMethods = new HashSet<string>(StringComparer.Ordinal)
        {
            "/oasis.web4.NftService/MintNft",
            "/oasis.web4.NftService/RemintNft",
            "/oasis.web4.SolanaService/MintSolanaNft"
        };

        internal static Decision RequireAvatar(HttpContext? context)
            => context?.Items["Avatar"] is IAvatar avatar && avatar.Id != Guid.Empty
                ? Decision.Allowed : Decision.Unauthenticated;

        public enum Decision { Allowed, Unauthenticated, Forbidden }

        public static Decision RequireWizard(HttpContext? httpContext)
        {
            if (httpContext?.Items["Avatar"] is not IAvatar avatar) return Decision.Unauthenticated;
            return avatar.AvatarType?.Value == AvatarType.Wizard ? Decision.Allowed : Decision.Forbidden;
        }

        public static string Message(Decision decision) => decision == Decision.Unauthenticated
            ? "Unauthorized. Send a valid JWT in the Authorization: Bearer header (authenticate first)."
            : "Forbidden. This operation requires a Wizard avatar.";
    }
}
