using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using HotChocolate;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.Web7.Core.Enums;
using NextGenSoftware.OASIS.Web7.Core.Managers;
using NextGenSoftware.OASIS.Web7.Core.Models;

namespace NextGenSoftware.OASIS.Web7.WebAPI.GraphQL
{
    /// <summary>
    /// Root Mutation type for WEB7 Collective Consciousness GraphQL API. Every field acts as the signed-in avatar; the optional
    /// avatarId arguments are kept only so existing documents still validate, and are ignored.
    /// </summary>
    public class Mutation
    {
        /// <summary>Creates a collective consciousness space owned by the signed-in avatar.</summary>
        public async Task<CollectiveConsciousnessSpace> CreateCollectiveSpaceAsync(
            string name,
            [Service] IHttpContextAccessor http,
            [GraphQLDeprecated(Web7GraphQLCaller.IgnoredAvatarIdReason)] string avatarId = null)
        {
            var manager = new CollectiveConsciousnessManager(Web7GraphQLCaller.AvatarId(http));
            return Web7GraphQLCaller.Unwrap(await manager.CreateSpaceAsync(name));
        }

        /// <summary>Joins one of the signed-in avatar's own consenting sessions to a space.</summary>
        public async Task<bool> JoinCollectiveSpaceAsync(
            string spaceId,
            string sessionId,
            [Service] IHttpContextAccessor http,
            [GraphQLDeprecated(Web7GraphQLCaller.IgnoredAvatarIdReason)] string avatarId = null)
        {
            var manager = new CollectiveConsciousnessManager(Web7GraphQLCaller.AvatarId(http));
            return Web7GraphQLCaller.Unwrap(await manager.JoinSpaceAsync(
                Web7GraphQLCaller.ParseId(spaceId, nameof(spaceId)), Web7GraphQLCaller.ParseId(sessionId, nameof(sessionId))));
        }

        /// <summary>
        /// Starts a new consent-gated symbiosis session for the signed-in avatar.
        /// retention defaults to Ephemeral per the Borg-Free Pledge sovereignty principle.
        /// </summary>
        public async Task<SymbiosisSession> StartSymbiosisSessionAsync(
            bool consentGranted,
            [Service] IHttpContextAccessor http,
            string retention = "Ephemeral",
            [GraphQLDeprecated(Web7GraphQLCaller.IgnoredAvatarIdReason)] string avatarId = null)
        {
            RetentionMode retentionMode = RetentionMode.Ephemeral;
            if (!string.IsNullOrWhiteSpace(retention) && !Enum.TryParse(retention, true, out retentionMode))
                throw Web7GraphQLCaller.Error("retention must be one of the RetentionMode values.", "INVALID_ARGUMENT");

            var manager = new SymbiosisSessionManager(Web7GraphQLCaller.AvatarId(http));
            return Web7GraphQLCaller.Unwrap(await manager.StartSessionAsync(consentGranted, retentionMode));
        }

        /// <summary>Submits a batch of raw bio-signal samples for one of the signed-in avatar's sessions and returns the freshly computed intention state.</summary>
        public async Task<IntentionState> SubmitSymbiosisSignalsAsync(
            string sessionId,
            List<BioSignalSample> samples,
            [Service] IHttpContextAccessor http,
            [GraphQLDeprecated(Web7GraphQLCaller.IgnoredAvatarIdReason)] string avatarId = null)
        {
            var manager = new SymbiosisSessionManager(Web7GraphQLCaller.AvatarId(http));
            return Web7GraphQLCaller.Unwrap(await manager.SubmitSignalsAsync(Web7GraphQLCaller.ParseId(sessionId, nameof(sessionId)), samples));
        }

        /// <summary>Ends one of the signed-in avatar's symbiosis sessions.</summary>
        public async Task<bool> EndSymbiosisSessionAsync(
            string sessionId,
            [Service] IHttpContextAccessor http,
            [GraphQLDeprecated(Web7GraphQLCaller.IgnoredAvatarIdReason)] string avatarId = null)
        {
            var manager = new SymbiosisSessionManager(Web7GraphQLCaller.AvatarId(http));
            return Web7GraphQLCaller.Unwrap(await manager.EndSessionAsync(Web7GraphQLCaller.ParseId(sessionId, nameof(sessionId))));
        }
    }
}
