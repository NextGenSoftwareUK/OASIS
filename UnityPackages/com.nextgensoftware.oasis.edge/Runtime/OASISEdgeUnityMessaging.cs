using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Edge.Messaging;
using NextGenSoftware.OASIS.Edge.NearbySync;
using UnityEngine;

namespace NextGenSoftware.OASIS.Edge.Unity
{
    /// <summary>
    /// Offline-first OASIS messaging for a Unity game (Our World and others). Add it next to
    /// <see cref="OASISEdgeUnityHost"/>, initialize the host, then call <see cref="Initialize"/>. Messages are kept
    /// on the device, queued while offline and delivered once through the host's HyperDrive outbox.
    /// </summary>
    [RequireComponent(typeof(OASISEdgeUnityHost))]
    public sealed class OASISEdgeUnityMessaging : MonoBehaviour
    {
        private HttpClient _client;
        private IEdgeMessagingApi _api;

        /// <summary>Send with <c>Service.SendAsync</c>; subscribe to <c>Service.MessageReceived</c>.</summary>
        public EdgeMessagingService Service { get; private set; }

        public void Initialize(Guid avatarId, Uri onodeBaseAddress, string bearerToken) =>
            Initialize(avatarId, onodeBaseAddress, bearerToken, null);

        /// <summary>The host owns the optional nearby session and closes it on sign-out.</summary>
        public void Initialize(Guid avatarId, Uri onodeBaseAddress, string bearerToken, NearbySession nearby)
        {
            if (nearby != null && nearby.AvatarId != avatarId)
                throw new ArgumentException("Nearby session belongs to another avatar.", nameof(nearby));
            if (Service != null) throw new InvalidOperationException("Messaging is already initialized.");
            var host = GetComponent<OASISEdgeUnityHost>();
            if (!host.IsInitialized) throw new InvalidOperationException("Initialize OASISEdgeUnityHost first.");

            _client = new HttpClient { BaseAddress = onodeBaseAddress };
            SetBearerToken(bearerToken);
            _api = new HttpEdgeMessagingApi(_client);
            var store = new EdgeMessageStore(Path.Combine(Application.persistentDataPath, $"oasis-messages-{avatarId:N}.json"));
            Service = new EdgeMessagingService(avatarId, store, new EdgeRuntimeMessageCommandQueue(host.Client.Runtime),
                nearby?.Node, nearby?.Identity);
        }

        /// <summary>Call after the host refreshes the avatar's token.</summary>
        public void SetBearerToken(string bearerToken)
        {
            if (_client != null) _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        }

        /// <summary>Pulls new messages from the hosted node.</summary>
        public Task<OASISResult<int>> SyncAsync(CancellationToken cancellationToken = default) =>
            Service == null
                ? throw new InvalidOperationException("Messaging is not initialized.")
                : Service.SyncFromServerAsync(_api, cancellationToken);

        private void OnDestroy()
        {
            Service?.Dispose();
            _client?.Dispose();
        }
    }
}
