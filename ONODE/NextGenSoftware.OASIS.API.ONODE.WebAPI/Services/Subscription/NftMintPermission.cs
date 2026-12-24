using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    /// <summary>
    /// The one check behind every minting operation of this API: a Wizard, or an active paid plan. The plan is read
    /// from the subscription records for the signed-in avatar, never from the request or the avatar's own data.
    /// </summary>
    public static class NftMintPermission
    {
        public enum Outcome { Allowed, Unauthenticated, PlanRequired, PlanUnavailable, NotYetAvailable }

        public static bool HasActivePaidPlan(SubscriptionRecord record, DateTime utcNow) =>
            record != null && record.IsBillingAdmissionOpen &&
            NftMintPlanRule.IsActivePaidPlan(record.PlanId, record.Status, record.CurrentPeriodEnd, utcNow);

        public static async Task<Outcome> CheckAsync(IAvatar avatar, IServiceProvider services)
        {
            if (avatar == null || avatar.Id == Guid.Empty)
                return Outcome.Unauthenticated;
            if (avatar.AvatarType?.Value == AvatarType.Wizard)
                return Outcome.Allowed;

            try
            {
                var subscriptions = services.GetRequiredService<ISubscriptionService>();
                var record = await subscriptions.GetSubscriptionAsync(avatar.Id.ToString("D"));
                if (!HasActivePaidPlan(record, DateTime.UtcNow))
                    return Outcome.PlanRequired;

                var dna = services.GetService<NextGenSoftware.OASIS.API.DNA.OASISDNA>()
                    ?? NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNA;
                return NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager.PaidPlanMintingOpen(dna)
                    ? Outcome.Allowed
                    : Outcome.NotYetAvailable;
            }
            catch (Exception exception)
            {
                services?.GetService<ILoggerFactory>()?.CreateLogger(typeof(NftMintPermission))
                    .LogError(exception, "The plan of avatar {AvatarId} could not be read, so minting was refused.", avatar.Id);
                return Outcome.PlanUnavailable;
            }
        }

        public static Task<Outcome> CheckAsync(HttpContext context) =>
            CheckAsync(context?.Items["Avatar"] as IAvatar, context?.RequestServices);

        /// <summary>For the Solana mint operations, which do not go through the NFT manager.</summary>
        public static async Task<string> RefuseSolanaMintAsync(Guid avatarId, string collectionAddress)
        {
            var nfts = new NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager(avatarId);
            return await nfts.RefuseMintChainAsync(new[] { ProviderType.SolanaOASIS })
                ?? await nfts.RefuseCollectionUseAsync(collectionAddress, avatarId);
        }

        public static string Message(Outcome outcome) => outcome switch
        {
            Outcome.Unauthenticated => "Unauthorized. Send a valid JWT in the Authorization: Bearer header (authenticate first).",
            Outcome.PlanUnavailable => NftMintPlanRule.PlanUnavailableMessage,
            Outcome.NotYetAvailable => NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager.PaidMintingNotAvailableMessage,
            _ => NftMintPlanRule.PlanRequiredMessage
        };

        public const string PlanRequiredErrorCode = "NFT_MINT_PLAN_REQUIRED";
        public const string PlanUnavailableErrorCode = "NFT_MINT_PLAN_UNAVAILABLE";

        /// <summary>The code clients branch on; the message is for people.</summary>
        public static string ErrorCode(Outcome outcome) => outcome switch
        {
            Outcome.Unauthenticated => "AUTH_NOT_AUTHENTICATED",
            Outcome.PlanUnavailable => PlanUnavailableErrorCode,
            Outcome.NotYetAvailable => NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager.PaidMintingNotAvailableErrorCode,
            _ => PlanRequiredErrorCode
        };

        public static int StatusCode(Outcome outcome) => outcome switch
        {
            Outcome.Unauthenticated => StatusCodes.Status401Unauthorized,
            Outcome.PlanUnavailable or Outcome.NotYetAvailable => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status403Forbidden
        };
    }
}
