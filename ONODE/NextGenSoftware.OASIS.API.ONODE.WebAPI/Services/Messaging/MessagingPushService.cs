using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Messaging;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Messaging
{
    /// <summary>
    /// Push for the messaging API: registers an avatar's browsers and devices and, when a message is stored for them,
    /// sends each a "new message" push. The push carries only the conversation id and the sender: never message text,
    /// which is end-to-end encrypted and is fetched by the app after it wakes.
    /// </summary>
    public sealed class MessagingPushService
    {
        private readonly MessagingPushSettings _settings;
        private readonly IPushSubscriptionStore _store;
        private readonly IWebPushSender _sender;

        public MessagingPushService(MessagingPushSettings settings, IPushSubscriptionStore store, IWebPushSender sender)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _sender = sender ?? throw new ArgumentNullException(nameof(sender));
        }

        private static MessagingPushService _current;
        private static int _subscribed;

        /// <summary>The configured service, set once at startup. Null until then.</summary>
        public static MessagingPushService Current { get => _current; set => _current = value; }

        /// <summary>Hooks the manager's MessageStored event once. Call before any send path runs (idempotent, cheap).</summary>
        public static void EnsureSubscribed(MessagingManager manager)
        {
            var service = _current;
            if (service == null || manager == null || System.Threading.Interlocked.Exchange(ref _subscribed, 1) == 1) return;
            manager.MessageStored += (message, recipients) => _ = service.NotifyAsync(message, recipients);
        }

        public bool Enabled => _settings.Enabled && !string.IsNullOrWhiteSpace(_settings.VapidPublicKey) && !string.IsNullOrWhiteSpace(_settings.VapidPrivateKey);

        public OASISResult<MessagingVapidKey> GetVapidKey() =>
            new OASISResult<MessagingVapidKey> { Result = new MessagingVapidKey { Enabled = Enabled, PublicKey = Enabled ? _settings.VapidPublicKey : null } };

        /// <summary>Registers (or refreshes) a subscription. The same endpoint is one subscription: re-registering replaces it.</summary>
        public async Task<OASISResult<MessagingPushSubscription>> RegisterAsync(Guid avatarId, RegisterPushSubscriptionRequest request)
        {
            var result = new OASISResult<MessagingPushSubscription>();
            if (!Enabled) { OASISErrorHandling.HandleError(ref result, "Push notifications are not enabled on this server."); return result; }
            var invalid = Validate(request);
            if (invalid != null) { OASISErrorHandling.HandleError(ref result, invalid); return result; }

            var list = await _store.ListAsync(avatarId);
            if (list.IsError) { OASISErrorHandling.HandleError(ref result, list.Message, list.Exception); return result; }
            var same = list.Result.FirstOrDefault(s => string.Equals(s.Endpoint, request.Endpoint, StringComparison.Ordinal));
            if (same == null && list.Result.Count >= _settings.MaximumSubscriptionsPerAvatar)
            {
                OASISErrorHandling.HandleError(ref result, $"An avatar can have at most {_settings.MaximumSubscriptionsPerAvatar} push subscriptions. Remove one first.");
                return result;
            }
            return await _store.SaveAsync(new MessagingPushSubscription
            {
                Id = same?.Id ?? Guid.NewGuid(), AvatarId = avatarId, Endpoint = request.Endpoint, P256dh = request.P256dh, Auth = request.Auth,
                DeviceId = request.DeviceId, Platform = request.Platform ?? MessagingPushPlatforms.WebPush, CreatedAt = same?.CreatedAt ?? DateTime.UtcNow
            });
        }

        public Task<OASISResult<List<MessagingPushSubscription>>> ListAsync(Guid avatarId) => _store.ListAsync(avatarId);

        public Task<OASISResult<bool>> DeleteAsync(Guid avatarId, Guid subscriptionId) => _store.DeleteAsync(avatarId, subscriptionId);

        /// <summary>Called when a message was stored. Never throws: a failed push must not affect the send.</summary>
        public async Task NotifyAsync(Message message, IReadOnlyList<Guid> recipients)
        {
            if (!Enabled || message == null || recipients == null) return;
            var payload = JsonSerializer.Serialize(new { type = "message", conversationId = message.EffectiveConversationId, fromAvatarId = message.FromAvatarId });
            foreach (var recipient in recipients.Distinct().Where(r => r != message.FromAvatarId))
            {
                try
                {
                    var list = await _store.ListAsync(recipient);
                    if (list.IsError) continue;
                    foreach (var sub in list.Result)
                    {
                        PushDeliveryOutcome outcome;
                        try { outcome = await _sender.SendAsync(sub, payload, _settings.TimeToLiveSeconds); }
                        catch (Exception) { outcome = PushDeliveryOutcome.Failed; }
                        if (outcome == PushDeliveryOutcome.Gone) await _store.DeleteAsync(recipient, sub.Id);
                    }
                }
                catch (Exception)
                {
                    // One recipient's storage problem must not stop the others, and never the message send.
                }
            }
        }

        private string Validate(RegisterPushSubscriptionRequest r)
        {
            if (r == null) return "The request body is required.";
            if (!string.Equals(r.Platform ?? MessagingPushPlatforms.WebPush, MessagingPushPlatforms.WebPush, StringComparison.OrdinalIgnoreCase))
                return $"Platform '{r.Platform}' is not supported yet. Only 'webpush' is.";
            r.Platform = MessagingPushPlatforms.WebPush;
            if (!Uri.TryCreate(r.Endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || r.Endpoint.Length > 2048 || !string.IsNullOrEmpty(uri.UserInfo))
                return "Endpoint must be an https push service URL.";
            if (!IsAllowedHost(uri.Host))
                return "Endpoint is not on an allowed push service.";
            if (!IsBase64Url(r.P256dh, 65, 65) || r.P256dh[0] != 'B')
                return "P256dh must be the base64url subscriber public key (65 bytes).";
            if (!IsBase64Url(r.Auth, 16, 16))
                return "Auth must be the base64url auth secret (16 bytes).";
            return null;
        }

        private bool IsAllowedHost(string host)
        {
            host = host.TrimEnd('.').ToLowerInvariant();
            return (_settings.AllowedEndpointHostSuffixes ?? new List<string>()).Select(x => x.Trim().TrimStart('.').ToLowerInvariant())
                .Any(suffix => suffix.Length > 0 && (host == suffix || host.EndsWith("." + suffix, StringComparison.Ordinal)));
        }

        private static bool IsBase64Url(string value, int minBytes, int maxBytes)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 200 || value.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_'))) return false;
            try
            {
                var padded = value.Replace('-', '+').Replace('_', '/');
                padded += new string('=', (4 - padded.Length % 4) % 4);
                var bytes = Convert.FromBase64String(padded);
                return bytes.Length >= minBytes && bytes.Length <= maxBytes;
            }
            catch (FormatException) { return false; }
        }
    }
}
