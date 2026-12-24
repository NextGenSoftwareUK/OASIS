# OASIS Messaging: reusable offline-first component

One messaging component for every OASIS app (HerzApp, Our World, any WEB4 client): a backend in the WEB4 API, an offline-first engine in the existing npm package, drop-in UI in the six `@oasisomniverse/*` libraries, and Bluetooth/LAN/mesh sync in the Edge Runtime. See also [Edge offline messaging](EDGE_OFFLINE_MESSAGING.md).

## Pieces

| Layer | Where | What it gives you |
|---|---|---|
| Backend | `MessagingManager` (API.Core) + `MessagingController` (`api/messaging`) | Idempotent send, delivery/read receipts, cursor sync, conversations, groups, real-time push |
| Hosted command | `HyperDriveCommandExecutor` (`oasis.message-command.v1`) | Offline sends replay exactly once through the HyperDrive outbox |
| Engine | `@oasisomniverse/web4-api/messaging` (>= 2.1.0) | Local store, outbox, cursor sync, real-time, receipts, typing, token refresh, themable chat view |
| UI | `@oasisomniverse/react`, `vue`, `angular`, `svelte`, `nextjs`, `js` (>= 1.3.0) | `OASISMessaging` and `OASISChatWidget` |
| Edge | `NextGenSoftware.OASIS.Edge.NearbySync`, `NextGenSoftware.OASIS.Edge.Messaging` | BLE/Wi-Fi Direct/LAN/mesh transport, signed envelopes, gateway forwarding |

## Backend API (`api/messaging`)

| Endpoint | Purpose |
|---|---|
| `POST send` | Send with a client-generated id. Replaying the same id from the same sender returns the stored message; the same id from another sender is rejected. `toAvatarId` for direct, `conversationId` for a group |
| `GET sync?since=&limit=` | Messages after a cursor, oldest first, with `nextCursor` and `hasMore` |
| `GET conversations?limit=&offset=` | Direct and group conversations, most recently active first (default 100, at most 200 per page), with unread counts. Read from the conversation records; the unread count looks at the newest 1000 messages of each conversation at most |
| `POST mark-messages-delivered`, `POST mark-messages-read` | Receipts (per member for groups) |
| `POST realtime-ticket` | Single-use 30-second ticket for `wss://host/ws/messaging?ticket=...` (no token in the URL) |
| `GET presence?avatarIds=` | Which avatars are connected to this server instance |
| `POST groups`, `GET groups`, `POST groups/{id}/members`, `POST groups/{id}/leave`, `GET groups/{id}/messages` | Group conversations (creator manages members). Create and add only invite: invited avatars are listed in `pendingParticipantIds` (visible to the creator only) and see nothing of the group until they accept |
| `GET groups/invitations` | Groups the caller is invited to and has not answered: group id, title and inviter only |
| `POST groups/{id}/accept`, `POST groups/{id}/decline` | The invited avatar answers. Only the invitee can; anyone else gets `GROUP_INVITATION_NOT_FOUND`. After accepting the group is listed, readable and delivered to the member |

Sending is limited per avatar (`OASIS.Messaging` in the DNA: 60 a minute, 5000 a day, 200 group invitations a day by default). A refused send, group create or member add returns HTTP 429, error code `MESSAGE_RATE_LIMITED` and a `Retry-After` header. Chat sends (`api/chat/send-message/{sessionId}`) use the same count. The count is one allowance record per avatar and kind, raised in the same revision-checked write that decides the send, so requests that arrive together on several instances cannot overshoot the limit.

Real-time events on the socket: `message`, `receipt`, `typing` (client sends `{"type":"typing", ...}`).

**Scale-out:** push reaches sockets on the same server instance only. Clients always catch up from the durable `sync` cursor after a reconnect, so a message is never lost; push only makes it immediate. If you run several ONODE instances and want push across all of them, add a pub/sub backplane later (not required for correctness).

**Tokens:** JWTs last 15 minutes. After a long offline period the engine refreshes the session with the stored refresh token (`api/avatar/refresh-token`) and retries; if that fails it keeps messages queued and sets `authRequired` so the UI asks the user to sign in. Messages are never failed because a token expired.

## HerzApp (HerzID)

HerzApp signs the user in with HerzID/Avatar SSO, then hands the resulting `OASISClient` to the component. No messaging-specific auth is needed.

```jsx
import { OASISClient } from '@oasisomniverse/web4-api';
import { OASISChatWidget, OASISMessaging } from '@oasisomniverse/react';

const oasis = new OASISClient({ baseUrl: 'https://api.oasisomniverse.one' });
// After HerzID / OASIS SSO login (token + refreshToken from the auth response):
oasis.setToken(jwtToken, { refreshToken, avatarId });

export function HerzChat({ herzNames }) {
  return <OASISChatWidget client={oasis} theme="oasis" resolveName={(id) => herzNames[id] ?? id.slice(0, 8)} />;
}
// or a full page: <OASISMessaging client={oasis} theme="oasis" />
```

Use `resolveName` to show HerzID names. Groups work for HERZ circles: `controller.createGroup(title, participantIds)`. The chat works offline in the browser (messages saved locally, sent on reconnect). For true off-grid HERZ use (Bluetooth/mesh) the native shell uses the Edge packages below.

## Our World (Unity)

Our World runs on the Edge-enabled OGEngineClient. Messaging composes the same real components the end-to-end test uses (`EdgeRuntimeNearbyEndToEndTests`):

```csharp
var identity = new NearbyIdentity(savedKeyOrNull);                         // persist ExportPrivateKey() in the platform secure store
identity.TrustPeer(friendPublicKey, friendAvatarId);                        // after pairing (QR/NFC, or ONET binding while online)
var node = new NearbyNode(identity, new INearbyLink[] { new BleNearbyLink(blePort), new TcpNearbyLink() });
var transport = new ConnectivityRoutedSyncTransport(hostedHttpTransport, new NearbyPeerSyncTransport(node, gatewayNodeId), () => isOnline);
var runtime = new OASISEdgeRuntime(options, transport);
var chat = new EdgeMessagingService(avatarId, new EdgeMessageStore(path), new EdgeRuntimeMessageCommandQueue(runtime), node, identity);
await chat.SendAsync(friendAvatarId, "Meet at the shrine");
```

`blePort` is the platform shim (`IBleGattPort`) for Android/iOS. Bundling the two new assemblies into the `com.nextgensoftware.oasis.edge` Unity package happens through the Edge release pipeline (see ACTIONS-FOR-DAVID).

## Verification status

Verified here: backend against a real SQLite store (idempotency, receipts, sync paging, groups, events), the real Edge runtime with its SQLite outbox over a simulated radio and real TCP sockets (chunking, multi-hop relay, signature and avatar checks, duplicate suppression, exactly-once delivery), the npm engine (33 tests) and all six UI libraries (type-checked, rendered against a stubbed server). Not verified here: physical BLE/Wi-Fi Direct radios, Unity compilation, live deployment.

## Portal integrations

- **OPORTAL** (`OPORTAL-JS`, branch `dev`): the Messages popup mounts `createMessagingView`; `openMessagingModal(recipientId)` opens a direct thread.
- **STARNET** (`STARNET`, branch `main`): `/messaging` mounts the same view.
- Both install `@oasisomniverse/web4-api` from a pinned git commit until 2.1.0 is on npm.

View options added for portals: `resolveRecipient(input)` turns a typed username or email into an avatar id (throw to
show a message), `recipientPlaceholder` labels the box, and `view.refresh()` re-renders after names are learnt.

## End-to-end encryption (opt-in)

Content only; ids, participants, timestamps and receipts stay visible to the server and relays.

**Device keys.** Each device creates an ECDH P-256 key pair and publishes the public half. A device id is bound to
one avatar and one key; rotate by publishing a new device and revoking the old one. At most 20 active per avatar.

| REST (`api/messaging`) | Purpose |
|---|---|
| `POST device-keys` `{ deviceId, publicKey }` | Publish this device (idempotent). `publicKey` is base64 SubjectPublicKeyInfo. |
| `GET device-keys/{avatarId}` | Active keys of an avatar. |
| `POST device-keys/{deviceId}/revoke` | Stop encrypting to one of your devices. |
| `GET push-subscriptions/vapid-public-key` | Whether push is enabled and the VAPID public key a browser subscribes with. |
| `POST push-subscriptions` `{ endpoint, p256dh, auth, deviceId?, platform }` | Register a browser for "new message" pushes while the app is closed. The same endpoint replaces itself. `platform` is `webpush` today (`fcm`/`apns` are reserved). |
| `GET push-subscriptions` | Your push subscriptions. |
| `DELETE push-subscriptions/{subscriptionId}` | Remove one (for example on sign-out). |

gRPC and GraphQL stay limited to Wizard accounts, and the messaging operations on them act as the signed-in caller:
`PublishDeviceKey`/`publishDeviceKey`, `RevokeDeviceKey`/`revokeDeviceKey`, `GetMessages`/`messages`,
`GetConversation`/`conversation`, `GetNotifications`/`notifications`, `MarkMessagesAsRead`/`markMessagesAsRead` and
`MarkNotificationsAsRead`/`markNotificationsAsRead` have no avatar field or
argument (the old gRPC field number 1 and the name `avatar_id` are reserved). A Wizard cannot read, mark or publish for
another avatar; there is no admin path for it. The chat operations follow the same rule: `GetActiveChatSessions`, `GetChatStats` and `EndChatSession` (and their GraphQL forms) have no avatar field or argument (gRPC field numbers and names reserved), `GetChatHistory` and `StartChatSession` check the caller is a participant (the caller is always first in a new session), as REST does. Only `GetDeviceKeys`/`deviceKeys` still names an avatar: it returns
that avatar's public keys, as `GET device-keys/{avatarId}` does.

**Envelope.** `oasis-e2e:v1:` + base64 JSON `{ s, e, iv, ct, k: [{ d, iv, k }] }`. A random AES-256-GCM key encrypts
the content, bound to `oasis-e2e:v1|messageId|fromAvatarId`. For each recipient and sender device it is wrapped with
AES-256-GCM under `SHA-256(ECDH shared secret || "oasis-e2e:v1:" + deviceId)`.

**JavaScript.** `createMessagingController({ ..., encryption: 'whenAvailable' | 'required' })`; default `off`.
**.NET Edge.** `EdgeDeviceIdentity.Create`, `EdgeMessageCrypto.Encrypt` / `Decrypt`; the same test vector is checked
by both implementations. The host stores the private key in protected storage and publishes the public key.

**Safety numbers.** To catch a key swapped in the directory, two people compare a safety number out of band:
JavaScript `safetyNumber(myPublicKey, theirPublicKey)` / `deviceKeyFingerprint(publicKey)`, .NET
`EdgeKeyFingerprint.SafetyNumber` / `ForDevice`. Six groups of five digits per device from SHA-256 of the key; the pair
is the two fingerprints in sorted order, so both sides see the same 60 digits. The shared vector carries the expected
fingerprint, so both implementations stay in step.

**Server never sees plain text.** `MessagingE2eSqliteTests` sends a real envelope through `MessagingManager` on SQLite,
syncs it back unchanged, decrypts it on both devices, and scans every file of the store for the plain text.

**Verify screen.** In encrypted direct chats the shared view (every UI library and OPORTAL) shows a Verify button. It
lists one safety number per device of the other person; "mark as verified" records those keys, and a later key change
is flagged.

**Limits.** The key directory is trusted unless people compare safety numbers; a new device cannot read older messages; the browser engine keeps its private key beside the local history;
Unity's runtime may not provide AES-GCM, which has not been verified.

## Push notifications (closed app)

Enable with `OASIS.MessagingPush` in the DNA (`Enabled`, `VapidSubject`, `VapidPublicKey`, `VapidPrivateKey`; generate a
pair with `npx web-push generate-vapid-keys`; the private key is set only in the live DNA, never committed). When a message
is stored, each of the recipient's subscriptions gets a Web Push (RFC 8030, encrypted per RFC 8291, VAPID RFC 8292) with
`{ type: "message", conversationId, fromAvatarId }` and no message text. A 404 or 410 from the push service removes the
subscription. Endpoints must be https on `AllowedEndpointHostSuffixes` (FCM, Mozilla, Apple, Windows by default), and an
avatar may hold `MaximumSubscriptionsPerAvatar` (20). Key reference: `Docs/Devs/OASIS_DNA_Reference.md`.
