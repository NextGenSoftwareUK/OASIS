using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Messaging;
using LibPushSubscription = Lib.Net.Http.WebPush.PushSubscription;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Messaging
{
    /// <summary>
    /// Sends through Lib.Net.Http.WebPush: RFC 8291 payload encryption (aes128gcm) and RFC 8292 VAPID, which every
    /// browser push service (Chrome, Firefox, Safari, Edge) accepts. No push crypto is written here.
    /// </summary>
    public sealed class WebPushLibrarySender : IWebPushSender, IDisposable
    {
        private readonly VapidAuthentication _vapid;
        private readonly PushServiceClient _client;

        public WebPushLibrarySender(MessagingPushSettings settings, HttpClient http = null)
        {
            _vapid = new VapidAuthentication(settings.VapidPublicKey, settings.VapidPrivateKey) { Subject = settings.VapidSubject };
            _client = http == null ? new PushServiceClient() : new PushServiceClient(http);
            _client.DefaultAuthentication = _vapid;
            _client.DefaultAuthenticationScheme = VapidAuthenticationScheme.Vapid;
            _client.AutoRetryAfter = false; // a throttled push service must not hold the sending thread; the next message retries
        }

        public async Task<PushDeliveryOutcome> SendAsync(MessagingPushSubscription subscription, string payloadJson, int timeToLiveSeconds)
        {
            var target = new LibPushSubscription { Endpoint = subscription.Endpoint };
            target.SetKey(PushEncryptionKeyName.P256DH, subscription.P256dh);
            target.SetKey(PushEncryptionKeyName.Auth, subscription.Auth);
            try
            {
                await _client.RequestPushMessageDeliveryAsync(target, new PushMessage(payloadJson) { TimeToLive = timeToLiveSeconds });
                return PushDeliveryOutcome.Delivered;
            }
            catch (PushServiceClientException ex) when (ex.StatusCode == HttpStatusCode.Gone || ex.StatusCode == HttpStatusCode.NotFound)
            {
                return PushDeliveryOutcome.Gone;
            }
            catch (PushServiceClientException) { return PushDeliveryOutcome.Failed; }
            catch (HttpRequestException) { return PushDeliveryOutcome.Failed; }
        }

        public void Dispose() => _vapid.Dispose();
    }

    /// <summary>Stands in while push is switched off; nothing is ever sent because the service refuses first.</summary>
    public sealed class DisabledWebPushSender : IWebPushSender
    {
        public Task<PushDeliveryOutcome> SendAsync(MessagingPushSubscription subscription, string payloadJson, int timeToLiveSeconds) =>
            throw new InvalidOperationException("Push notifications are not enabled on this server.");
    }
}
