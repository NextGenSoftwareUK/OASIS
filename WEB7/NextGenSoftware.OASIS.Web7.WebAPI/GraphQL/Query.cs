using System;
using System.Threading.Tasks;
using HotChocolate;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.Web7.Core.Managers;
using NextGenSoftware.OASIS.Web7.Core.Models;

namespace NextGenSoftware.OASIS.Web7.WebAPI.GraphQL
{
    /// <summary>
    /// Root Query type for WEB7 Collective Consciousness GraphQL API. Every field acts as the signed-in avatar; the optional
    /// avatarId arguments are kept only so existing documents still validate, and are ignored.
    /// </summary>
    public class Query
    {
        /// <summary>Returns the aggregate intention state of a space the signed-in avatar created or joined.</summary>
        public async Task<IntentionState> GetIntentionStateAsync(
            string spaceId,
            [Service] IHttpContextAccessor http,
            [GraphQLDeprecated(Web7GraphQLCaller.IgnoredAvatarIdReason)] string avatarId = null)
        {
            var manager = new CollectiveConsciousnessManager(Web7GraphQLCaller.AvatarId(http));
            return Web7GraphQLCaller.Unwrap(await manager.GetAggregateFieldAsync(Web7GraphQLCaller.ParseId(spaceId, nameof(spaceId))))?.AggregateState;
        }

        /// <summary>
        /// Returns a space the signed-in avatar created or joined, with its aggregate intention state. Participant session
        /// ids are returned only to the space's creator.
        /// </summary>
        public async Task<CollectiveConsciousnessSpace> GetCollectiveSpaceAsync(
            string spaceId,
            [Service] IHttpContextAccessor http,
            [GraphQLDeprecated(Web7GraphQLCaller.IgnoredAvatarIdReason)] string avatarId = null)
        {
            var manager = new CollectiveConsciousnessManager(Web7GraphQLCaller.AvatarId(http));
            return Web7GraphQLCaller.Unwrap(await manager.GetAggregateFieldAsync(Web7GraphQLCaller.ParseId(spaceId, nameof(spaceId))));
        }

        /// <summary>Returns one of the signed-in avatar's symbiosis sessions.</summary>
        public async Task<SymbiosisSession> GetSymbiosisSessionAsync(
            string sessionId,
            [Service] IHttpContextAccessor http,
            [GraphQLDeprecated(Web7GraphQLCaller.IgnoredAvatarIdReason)] string avatarId = null)
        {
            var manager = new SymbiosisSessionManager(Web7GraphQLCaller.AvatarId(http));
            return Web7GraphQLCaller.Unwrap(await manager.GetSessionAsync(Web7GraphQLCaller.ParseId(sessionId, nameof(sessionId))));
        }
    }
}
