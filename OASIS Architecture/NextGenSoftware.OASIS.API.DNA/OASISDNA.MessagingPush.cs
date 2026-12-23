using System;
using System.Collections.Generic;

namespace NextGenSoftware.OASIS.API.DNA
{
    /// <summary>
    /// Web Push (RFC 8030, VAPID RFC 8292, payload encryption RFC 8291) for the messaging API, so a signed-in avatar's
    /// installed OChat PWA or desktop app gets a "new message" prompt while it is closed. The push payload never
    /// carries message text.
    /// </summary>
    public class MessagingPushSettings
    {
        /// <summary>Turns push sending and subscription registration on. Off by default: with no VAPID keys nothing can be sent.</summary>
        public bool Enabled { get; set; } = false;
        /// <summary>VAPID contact, a <c>mailto:</c> or https URL the push services can reach the operator on.</summary>
        public string VapidSubject { get; set; } = string.Empty;
        /// <summary>VAPID public key (base64url, uncompressed P-256 point). Shown to apps by GET api/messaging/push-subscriptions/vapid-public-key.</summary>
        public string VapidPublicKey { get; set; } = string.Empty;
        /// <summary>VAPID private key (base64url). Set only in the live DNA (Railway OASIS_DNA_JSON); keep it empty in every file in Git.</summary>
        public string VapidPrivateKey { get; set; } = string.Empty;
        /// <summary>Most subscriptions (browsers/devices) one avatar can register. Registering past the limit is refused.</summary>
        public int MaximumSubscriptionsPerAvatar { get; set; } = 20;
        /// <summary>How long a push service keeps an undelivered push before dropping it.</summary>
        public int TimeToLiveSeconds { get; set; } = 86400;
        /// <summary>
        /// Push services this ONODE will send to. A subscription's endpoint is a URL the avatar supplies and the server calls,
        /// so only https hosts equal to, or under, one of these names are accepted (Chrome, Firefox, Safari, Edge by default).
        /// </summary>
        // Replaced, not appended: a configured list is the list, otherwise it is added to these defaults and grows on every save.
        [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
        public List<string> AllowedEndpointHostSuffixes { get; set; } = new List<string>
            { "fcm.googleapis.com", "push.services.mozilla.com", "push.apple.com", "notify.windows.com" };
    }
}
