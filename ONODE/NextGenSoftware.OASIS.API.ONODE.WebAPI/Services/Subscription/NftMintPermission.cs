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
    /// Other holders who may mint are admitted in <see cref="CheckAsync(IAvatar, IServiceProvider)"/>, beside the
    /// plan check; what a plan may mint, and how often, is limited in NFTManager where a mint is admitted.
    /// </summary>
    public static class NftMintPermission
    {
        public enum Outcome { Allowed, Unauthenticated, PlanRequired, PlanUnavailable, NotYetAvailable, FoundersUnverified }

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
                var dna = services.GetService<NextGenSoftware.OASIS.API.DNA.OASISDNA>()
                    ?? NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNA;
                if (!HasActivePaidPlan(record, DateTime.UtcNow))
                {
                    // A verified Founders holding also gives permission, once the quotas that count it are on.
                    var limits = dna?.OASIS?.SubscriptionConfig?.MintLimits;
                    var holdings = services.GetService<Founders.FounderHoldings>();
                    if (limits?.Enabled != true || !limits.Founders.Enabled || holdings == null)
                        return Outcome.PlanRequired;
                    var held = await holdings.TierAsync(avatar.Id);
                    if (held.IsError)
                        return Outcome.FoundersUnverified;
                    if (held.Result == null)
                        return Outcome.PlanRequired;
                }

                return dna?.OASIS?.NFT?.PaidPlanMintingEnabled == true ? Outcome.Allowed : Outcome.NotYetAvailable;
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
            Outcome.FoundersUnverified => Founders.FounderHoldings.CannotCheckMessage,
            Outcome.NotYetAvailable => NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager.PaidMintingNotAvailableMessage,
            _ => NftMintPlanRule.PlanRequiredMessage
        };

        public static int StatusCode(Outcome outcome) => outcome switch
        {
            Outcome.Unauthenticated => StatusCodes.Status401Unauthorized,
            Outcome.PlanUnavailable or Outcome.NotYetAvailable or Outcome.FoundersUnverified => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status403Forbidden
        };
    }
}
