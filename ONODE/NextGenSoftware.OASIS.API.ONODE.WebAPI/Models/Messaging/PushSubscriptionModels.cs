using System;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Messaging
{
    /// <summary>Registers one browser or device for push while its app is closed. Platform "webpush" is supported today;
    /// "fcm" and "apns" tokens are reserved for the native mobile apps.</summary>
    public class RegisterPushSubscriptionRequest
    {
        /// <summary>Push service URL from <c>PushSubscription.endpoint</c>. Must be https on an allowed push host.</summary>
        public string Endpoint { get; set; }
        /// <summary>Subscriber public key from <c>PushSubscription.getKey('p256dh')</c>, base64url.</summary>
        public string P256dh { get; set; }
        /// <summary>Auth secret from <c>PushSubscription.getKey('auth')</c>, base64url.</summary>
        public string Auth { get; set; }
        /// <summary>Optional messaging device id (the device key's id) this subscription belongs to.</summary>
        public Guid? DeviceId { get; set; }
        public string Platform { get; set; } = MessagingPushPlatforms.WebPush;
    }

    public static class MessagingPushPlatforms
    {
        public const string WebPush = "webpush";
    }

    /// <summary>A stored push subscription. The secrets (endpoint, keys) are returned only to their owner.</summary>
    public class MessagingPushSubscription
    {
        public Guid Id { get; set; }
        public Guid AvatarId { get; set; }
        public string Endpoint { get; set; }
        public string P256dh { get; set; }
        public string Auth { get; set; }
        public Guid? DeviceId { get; set; }
        public string Platform { get; set; } = MessagingPushPlatforms.WebPush;
        public DateTime CreatedAt { get; set; }
    }

    /// <summary>What the server needs to subscribe a browser.</summary>
    public class MessagingVapidKey
    {
        public bool Enabled { get; set; }
        /// <summary>Base64url uncompressed P-256 point, the <c>applicationServerKey</c> for <c>pushManager.subscribe</c>.</summary>
        public string PublicKey { get; set; }
    }
}
