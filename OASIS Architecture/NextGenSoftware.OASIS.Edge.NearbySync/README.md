# NextGenSoftware.OASIS.Edge.NearbySync

Nearby-device HyperDrive sync for the OASIS Edge Runtime: BLE, LAN/Wi-Fi Direct and multi-hop mesh relay with signed envelopes. Implements `IHyperDriveSyncTransport`, so the Edge runtime's outbox, cursors and conflict handling work unchanged. See `Docs/Devs/EDGE_OFFLINE_MESSAGING.md`.

## Local discovery for standalone Edge hosts

Keep discovery in the optional Edge NearbySync package. Mobile apps, IoT devices and desktop hosts can reference it independently of Unity, OGEngineClient and the hosted APIs. OGEngineClient is the game-facing wrapper around Edge, WEB4 and WEB5. Each host owns permissions, network interface selection, consent, secure identity storage and power policy.

For two previously paired devices on one IPv4 network, create a NearbyLanDiscovery on each device using its own LAN address. Start the hosting TcpNearbyLink before advertising. Both hosts should limit the discovery window and cancel it on suspension, sign-out or Battery Saver.

```csharp
using var window = new CancellationTokenSource(TimeSpan.FromSeconds(20));
var discovery = new NearbyLanDiscovery(localInterfaceAddress);
// On the hosting device, run until cancelled, handling OperationCanceledException.
await discovery.AdvertiseAsync(identity, startedLink, window.Token);
```

```csharp
// On the joining device, select the node from an existing trusted pairing.
var address = await discovery.FindAsync(identity, pairedNodeId, window.Token);
await startedLink.ConnectAsync(address.Address.ToString(), address.Port, window.Token);
```

Use NearbyNode and NearbyPeerSyncTransport for the signed exchange. Discovery alone conveys no authority to access data. The LAN must allow IPv4 multicast to 239.255.77.42 on UDP 43742 and TCP to the advertised listener. Clocks must agree within 30 seconds. Announcements carry a local IP, port, time, random nonce and signature. LAN observers can see the address. Signed announcements can be repeated during the freshness window. They provide no transport confidentiality. Never send bearer credentials over the raw TCP link.

This discovers Edge TCP listeners. Holochain conductor discovery and Bluetooth radio discovery have separate transports. The socket test uses two local peers and an echo responder. It does not exercise a mobile radio, persistent writes or hosted reconciliation.

## Combining LAN and Bluetooth

Use one NearbySession per avatar. Give it an already paired NearbyIdentity and a selected IPv4 address, a running IBleGattPort, or both. Relay forwarding requires explicit opt-in. The session bounds advertising and joining to 30 seconds. ConnectAsync accepts a paired node ID. AdvertiseAsync announces the listener. Both accept cancellation tokens.

Unity hosts can pass this session to the four-argument OASISEdgeUnityMessaging.Initialize overload. The host owns radio permissions and the lifetime of the port and identity. Stop messaging, dispose the session, then shut down the radio on sign-out or suspension. A new avatar needs its own session. Battery Saver should leave the regular hosted queue enabled.

NearbySessionTests exercises signed exchanges over a simulated Bluetooth port, a relay and a real loopback TCP link. Physical radio and cross-device tests remain separate.

## Standalone guest pairing

An app or IoT host can use NearbyGuestSession directly with its own IBleGattPort. No game client, account or web service is required. UnityNearbyGuest supplies the mobile port for Unity hosts. OGEngineClient can handle game rules above this layer.

1. Get permission and connect two radios. Create one guest session per device.
2. Await ExchangeAsync with a cancellation token. Show Comparison exactly, preserving case.
3. Have both people compare the complete codes in person. On mismatch or cancellation, dispose and start over. Only call Confirm with the displayed code after explicit approval. A device without a trusted way to compare should use pre-provisioned identities instead.
4. Use Node and PeerId for signed, non-sensitive messages. Dispose the session before closing the radio on pause or disconnect. The standalone host owns the radio.

Each session generates a fresh identifier. A match proves neither account ownership nor eligibility for rewards. Messages are signed but lack payload encryption. Keep private data and credentials out. This direct link does not enable automatic relaying or reconcile cloud data.
