using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Messaging;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Messaging
{
    /// <summary>Where push subscriptions are kept (OASIS holons in production, memory in unit tests).</summary>
    public interface IPushSubscriptionStore
    {
        Task<OASISResult<MessagingPushSubscription>> SaveAsync(MessagingPushSubscription subscription);
        Task<OASISResult<List<MessagingPushSubscription>>> ListAsync(Guid avatarId);
        Task<OASISResult<bool>> DeleteAsync(Guid avatarId, Guid subscriptionId);
    }

    public enum PushDeliveryOutcome
    {
        Delivered,
        /// <summary>The push service says the subscription no longer exists (404/410): remove it.</summary>
        Gone,
        /// <summary>A temporary failure. Keep the subscription; the message is still in the inbox.</summary>
        Failed
    }

    /// <summary>Sends one encrypted Web Push (RFC 8291) signed with the server's VAPID key (RFC 8292).</summary>
    public interface IWebPushSender
    {
        Task<PushDeliveryOutcome> SendAsync(MessagingPushSubscription subscription, string payloadJson, int timeToLiveSeconds);
    }
}
