# Messaging: remaining work ledger

Updated 8 December 2026 (second batch). Owner request: finish all of it without stopping.

Progress: 4/7 remaining items done in engineering; 2 wait on David (HerzApp repository, G2 device tests); item 7 (OChat)
is 3/3 batches done in engineering (app, PWA, Capacitor, Tauri, CI and tests; nearby Bluetooth; push to a closed app on web, PWA
and desktop). Native iOS/Android push (FCM, APNs) and the live VAPID keys wait on David (G5, G6).
Our World's mount (item 4) is code-ready and waits only on the next real global release.

Note: on 8 December the ledger on Development still showed the 29 November list. The 30 November update (commit
`c21c43370b`) had been overwritten by an older copy of this file. This version restores it and adds the 8 December work.

## Done
- WEB4 `api/messaging` (idempotent send, receipts, sync, groups, realtime), on Development and master.
- Edge.NearbySync and Edge.Messaging, in the solution; WebAPI builds and hub tests pass.
- SDK 2.1.0 and six UI libraries on `main`; OPORTAL (`dev` and `main`) and STARNET (`main`) use the shared view.

## Remaining list (from 29 November), status

| # | Item | Status |
|---|------|--------|
| 1 | End-to-end content encryption | Done. Device-key directory (REST, gRPC, GraphQL, MCP index, SDK, Postman; `c21c43370b`, Warp's outage fix in PR 564), JavaScript engine and .NET Edge on one shared vector. 8 Dec: test that WEB4 stores and syncs only the envelope; SDK test of the shared vector; device-key safety numbers in both languages; Edge.Messaging test harness. |
| 2 | Android and iOS `IBleGattPort` | Done for compilation: `Edge.NearbySync.Ble`. 8 Dec: CI job `edge-nearby-ble-compile.yml` builds `net10.0-android` and `net10.0-ios` and runs the portable unit tests and harness. Radio behaviour needs real devices (item 6). |
| 3 | Edge.NearbySync and Edge.Messaging in the Unity package build | Done (`Scripts/build_edge_unity_package.ps1`, `OASISEdgeUnityMessaging`). Ships with the next real global release. |
| 4 | Our World mounts the messaging service | Waits on item 3's release. Our World vendors the Edge package (`Packages/com.nextgensoftware.oasis.edge`, still the older build without the messaging assemblies). Once the release refreshes it, add `OASISEdgeUnityMessaging` beside the host in `Assets/_Game/Scripts/OASISIntegration/OurWorldEdgeRuntime.cs` and call `Initialize` after `AttachAuthenticatedSessionAsync`. |
| 5 | HerzApp | No repository. ACTIONS-FOR-DAVID G4 asks where it lives. |
| 6 | Physical device tests | David, ACTIONS-FOR-DAVID G2 (Bluetooth, mesh relay, Unity AES-GCM on Android and iOS). |

| 7 | OChat, the standalone messenger (`NextGenSoftwareUK/OChat`) | Batches 1-3/3 done (8-9 Dec). Batch 1: one web codebase as PWA, Capacitor iOS/Android, Tauri desktop; avatar login, E2E on by default, devices and safety-number screens, groups, receipts, offline queue, background notifications; CI builds web, APK, unsigned iOS, Windows, macOS, Linux; unit, Playwright e2e and harness tests. Batch 2 (done 9 Dec): TypeScript port of Edge.NearbySync (framing, signed envelopes, relay, node ids) checked against .NET by a shared vector, the `OChatNearby` Capacitor plugin (Android Java, iOS Swift) on the OASIS GATT profile, in-person pairing codes, pairwise encrypted nearby messages and a Nearby tab. Batch 3 (done 9 Dec): push to a closed app. WEB4 `api/messaging/push-subscriptions` (register, list, delete, VAPID public key; Web Push RFC 8030/8291/8292 through Lib.Net.Http.WebPush; payload carries no message text; dead endpoints removed on 404/410); OChat subscribes through its service worker after sign-in and unsubscribes on sign-out. `platform: fcm\|apns` is reserved on the same routes. Waits on David: store accounts G5 (and FCM/APNs keys), live VAPID keys G6. |
## Further open items
- Promote to OASIS `master` through the normal release snapshot.
- npm trusted publishing (David, G3), then publish `web4-api` with safety numbers and the UI libraries.
- Safety-number screen: in PRs (SDK 2.3.0 #10, six UI libraries 1.4.0, OPORTAL-JS #8). Publish web4-api 2.3.0 and the UI libraries
  to npm once they merge.
- BLE compile job (`edge-nearby-ble-compile.yml`): first run queued on a macOS runner on 8 Dec; result to be checked.
- Our World mount waits for the next real global release (Edge package refresh). Nothing to do before then.

## Work log

### 2026-12-08 (branch `work/messaging-remaining`)
- Found items 1 to 3 already built on Development (`c21c43370b`, 30 Nov); the ledger had been overwritten by an older copy.
- Added `MessagingE2eSqliteTests`: a real envelope through `MessagingManager` on SQLite, synced back unchanged, decrypted
  on both devices, and every store file scanned for the plain text. HyperDrive integration messaging tests: 14/14 pass.
- Added `EdgeKeyFingerprint` (.NET) and `deviceKeyFingerprint` / `safetyNumber` (SDK), and the expected fingerprint in
  the shared vector (both copies identical). Edge.Messaging unit tests 17/17, NearbySync 21/21, SDK messaging 40/40.
- Added `NextGenSoftware.OASIS.Edge.Messaging.TestHarness` (9/9 checks with real keys) and the CI job
  `edge-nearby-ble-compile.yml`. The Android and iOS compile runs in CI only (this PC has no mobile workloads).
- SDK branch `work/messaging-e2e-vector` in OASIS-API-Javascipt-Package-WEB4 (vector test, safety numbers, docs).
- No endpoint changed, so the REST, gRPC, GraphQL, MCP, Postman and API reference surfaces need no update; the new
  functions are client-side and documented in the SDK (`docs/messaging-encryption.md`) and the messaging component doc.

### 2026-12-08, second batch (Tech Lead merged OASIS 595 as 53deab49d8 and SDK 9 as 47f4463724)
- SDK 2.3.0 (PR #10): `getSafetyNumbers`, `markSafetyNumbersVerified` and `clearSafetyNumberVerification` on the
  controller (verification stored per key, changed keys flagged), and a Verify screen in the shared view for encrypted
  direct chats (`showSafetyNumbers`, `view.showSafetyNumbers(avatarId)`). Messaging tests 43/43, root tests 21/21.
- UI libraries 1.4.0 (React #11, Vue #1, Svelte #1, NextJS #1, Angular #1, JS #1): pass `encryption` and
  `showSafetyNumbers` through. The JS library gains `npm test` (jsdom, 2/2); the other five have no test setup, and the
  screen itself is tested in the SDK.
- OPORTAL-JS #8: `encryption: 'whenAvailable'` with the Verify screen, SDK pin moved to 2.3.0, endpoint map regenerated
  (device-key routes), and a new delivered-bundle test. 53/53 portal checks pass.
- Fixed along the way: four OPORTAL bundle checks used a sandbox without TextEncoder, TextDecoder, atob and btoa (any SDK
  past 2.1.0 failed them). The Developer Portal fragment cache key had been stale on OPORTAL `dev` since 73ede14
  (`test-developer-portal-focus` was failing). `Scripts/api_version_sync.py` now re-stamps that key when it edits the
  fragment.
- Our World: waits for the next real global release, as recorded above.


### 2026-12-08, third batch (OChat, ledger item 7)
- New private repo `NextGenSoftwareUK/OChat`: Vite + TypeScript app on the shared SDK messaging engine (web4-api at
  `af202b98`), PWA (manifest, service worker), Capacitor 6 Android/iOS projects, Tauri 2 desktop shell.
- Tests: unit 15/15 (Vitest), harness 9/9 (two real SDK clients against a local WEB4 stand-in, or a live WEB4 by env),
  Playwright e2e 7/7 (encrypted chat with receipts and envelope-only storage, safety numbers, offline queue, groups,
  devices/settings/sign-out, PWA). Commit `cc8c8f5` on `Development` and `main`; CI builds every target unsigned.
- Incoming chats show the sender's username (looked up by avatar id), not a short id.
- SDK fix found while building it: device-key routes were prefixed twice (`af202b98`, in SDK PR #10), plus
  `revokeDeviceKey`, `getMyDevices` and `revokeDevice`.
- Open: batch 2 (Nearby plugin), batch 3 (closed-app push), store accounts (G5).

### 2026-12-14 (batch B4: group consent, storage-layer paging, send limits)
- Group consent: a person added to a group is invited and must accept. New `groups/invitations`, `groups/{id}/accept`,
  `groups/{id}/decline`; members, reads, message loads and fan-out use accepted members only.
- Paging: sync, message lists, conversation list, summary and group messages are answered by the provider through typed
  queries (filter, cursor, order and page window); the full-history loader is gone. Conversation records now hold the
  newest message and activity time, written at send time.
- Send limits: `OASIS.Messaging` DNA (60 a minute, 5000 a day, 200 invitations a day), counted from stored records;
  `MESSAGE_RATE_LIMITED` is HTTP 429 with `Retry-After` on WEB4.
- Open at the end of the build (all closed in the review entry below): records stored before this change lacked the new
  keys; two ONODE instances could race on one conversation record; clients had to show invitations; the gRPC and GraphQL
  sends took a caller-supplied sender id.

### 2026-12-14, B4 review (independent reviewer, same branch `security/a3-b4-messaging`)
- Older records: a store upgrade runs once per manager before any paged read. It selects only records still missing a
  key (typed query on `Exists`), stamps each message's receipt time, creates the direct-conversation record and the
  newest-message fields from the messages themselves, stamps groups with no message yet, and stamps chat messages'
  `TimestampTicks` so they count towards the send limit. Each write is conditional, so it is idempotent and safe on
  several instances. One read path only. SQLite test stores records in the older shape and reads them through sync,
  lists, conversation list, conversation and group reads.
- Several instances: WEB4 can run more than one Railway replica, so the process lock was replaced by optimistic writes.
  `HolonManager.UpdateSystemRecordAsync` reads the record with its provider revision, decides, and writes against that
  revision (create-only for new records); a conflict re-reads and decides again (8 attempts, then
  `SYSTEM_RECORD_WRITE_CONTENDED`). Used for group create/accept/decline/leave/invite, conversation activity, receipts,
  device keys and new messages. SQLite tests interleave a second instance's commit (V2 and Legacy) and prove it is kept.
- Sender is always the caller: gRPC `SendMessageRequest.from_avatar_id` and `SendChatMessageRequest.sender_id` are
  reserved, the GraphQL `sendMessage`/`sendChatMessage` mutations lost their sender argument, and MCP
  `web4_message_send`/`web4_chat_send_message` lost `fromAvatarId`/`avatarId` (Wizards included). Catalogues, tool
  reference and READMEs updated; tests check the proto descriptors, the GraphQL schema and the tool parameters.
- Paging bounds: every message page is clamped to 1..500 with offset >= 0; sync no longer splits messages that share
  one receipt instant across a page boundary.
- Deployed store: WEB4 runs on MongoDBOASIS; a test plans every query messaging runs against the MongoDB capabilities.
  A store without typed queries (LocalFile) answers an error, never an empty inbox (tested).
- Send limits: chat and messages share one allowance, invitations are counted separately, every surface reaches the
  same Core check, and there are no system sends to block. Residual (closed in B4b above): concurrent requests at the
  limit could each pass the count before either was stored.
- Clients: SDK, OChat and OPORTAL-JS show invitations with accept and decline (branches `security/a3-b4-messaging`, not
  pushed); the STAR WebUI downloadable client gained the invitation calls and its chat calls now use the real routes.
- Still open: push the SDK branch so OChat and OPORTAL `npm ci` resolve it; publish the SDK so the UI libraries pick
  up the invitation screen; notification and chat-history caches are per process (a second instance sees them only
  after a store read); the first messaging call after a deploy waits for the upgrade, which is long on a big history.
- Docs in this entry are on the task branch only; this reviewer may not push, so they reach `Development` and `master`
  with the batch merge.

### 2026-12-20 (batch B4b: exact send limits, caller-only avatar arguments; branch `security/a3-b4b-messaging`)
- Send limits no longer overshoot. Each avatar has one allowance record per kind (`send`, `invite`; a fixed id derived from
  the avatar, entity type `messagingQuota`, owned by the messaging managers so an ordinary save cannot reset or forge it).
  `MessageSendQuota` reserves the share with `HolonManager.UpdateSystemRecordAsync` (read with the provider revision,
  check, raise, write against that revision, re-decide on a conflict), before the message, chat message or group is
  stored. One invariant for direct, group, chat and invitations, under HyperDrive V2 and Legacy; no in-process lock. The
  allowance of an avatar with no record yet is counted once from its stored records, so older records still count. A
  window is 60 buckets, so a send counts for up to 1/60 of the window longer, never shorter. A reservation is spent
  even if the send then fails.
- Tests (SQLite, real managers): a second instance uses the whole allowance between the waiting send's decision and its
  write; the waiting send must be refused and exactly the limit stored. Per minute, per day, Legacy, chat vs direct (both
  ways), group invitations; plus no limits means nothing is counted, and the allowance cannot be reset through an
  ordinary save. These six failed on the B4 code (the waiting send was stored) and pass now. True parallel sends cannot
  be exercised on the shared SQLite connection (one DbContext), hence the deterministic interleaving used for the
  concurrent-writer tests.
- Avatar arguments: gRPC `GetMessages`, `GetConversation`, `GetNotifications`, `MarkMessagesAsRead`,
  `MarkNotificationsAsRead`, `PublishDeviceKey` and `RevokeDeviceKey` lost `avatar_id` (field 1 and the name reserved), the
  GraphQL fields lost `avatarId`, and MCP `web4_message_get`, `web4_message_get_conversation`, `web4_message_mark_read`,
  `web4_notification_get` and `web4_notification_mark_read` lost `avatarId`. All act as the signed-in caller. REST was
  already caller-bound (checked by a test). There is no admin path: a Wizard acting for another avatar is refused by there
  being no way to say it. `GetDeviceKeys` keeps its avatar argument (it returns public keys of the named avatar, as REST does).
- SDK, OChat and OPORTAL-JS call REST only and pass no avatar id to these operations: no change.
- Chat sessions (follow-up in the same batch): gRPC `GetActiveChatSessions`, `GetChatStats` and `EndChatSession` lost their
  avatar fields (reserved), the GraphQL fields lost their arguments, MCP `web4_chat_get_active_sessions` and
  `web4_chat_end_session` lost theirs; gRPC and GraphQL chat history now check the caller is a participant (they read any
  session before); new sessions on gRPC, GraphQL and MCP must include the caller, who is placed first, as on REST.
- Open: the stored-record seed and the older `conversationInvite` records can go once every avatar has an
  allowance record.

### 2026-12-09 (OChat batch 3: push to a closed app)
- WEB4 (OASIS branch `work/messaging-safety-ui`): `api/messaging/push-subscriptions` (POST register, GET list, DELETE one,
  GET `vapid-public-key`), scoped to the caller, `OASISResult<T>`. `MessagingPushService` hooks `MessageStored`, sends Web
  Push to each recipient subscription through Lib.Net.Http.WebPush (RFC 8291 aes128gcm + RFC 8292 `vapid`), payload
  `{type, conversationId, fromAvatarId}` only, removes 404/410 endpoints. Registration refuses non-https or non-allow-listed
  push hosts (SSRF guard), bad key sizes, unknown platforms and more than 20 subscriptions per avatar.
- Found while testing: WebPush 1.0.13 (the first library tried) sends legacy `aesgcm` with a `WebPush` auth scheme, which
  Apple's push service rejects, so it was replaced before any release.
- DNA: new `OASIS.MessagingPush` (typed defaults in `OASISDNA.MessagingPush.cs`, `Enabled` false, keys empty). All 22 repo
  copies plus the 2 STAR ODK templates (STAR-ODK branch `work/dna-messaging-push`, commit `0cec834`) updated;
  `check_dna_key_sync.py` 22/22; reference doc updated. Railway `OASIS_DNA_JSON` is not changed: it needs David's key pair (G6).
- Surfaces: REST, gRPC and GraphQL regenerated (`generate_rest_transport.py`; gRPC 595 and GraphQL 619 ops); web4-api SDK
  2.4.0 (`MessagingApi` methods, `enablePush`/`disablePush`, generated Messaging module, docs, CHANGELOG; SDK PR 11, stacked on PR 10);
  MCP route catalogue (OASIS-WEB6 branch `work/messaging-push-routes`, `ec41ae1`) and `api_surface_mcp_index.json`; Postman
  regenerated (863 requests); `Messaging-API.md`, `OASIS_MESSAGING_COMPONENT.md`. The OASISDocsWebsite REST reference has no
  messaging page at all, so there was nothing stale to update there.
- Tests: WebAPI unit 30/30 (24 push including the real sender against a stub push service, plus 6 hub); SDK messaging 50/50
  (5 new) and root 21 passed, 0 failed; integration `MessagingPushSqliteTests` over real SQLite and the real `MessagingManager`
  (no Atlas); OChat unit 38/38, harness all checks (3 new push checks), Playwright 8/8 (new: browser subscribes after
  sign-in, unsubscribes on sign-out).
- OChat `f328f2a` on `Development`: `src/push.ts`, service worker `push` and `notificationclick` handlers (generic "New
  message", one notification per conversation), mock WEB4 routes. It pins the SDK commit `c92c259` (PR 11); re-pin once PR
  10 and 11 merge.
- Open: live VAPID keys (G6), FCM/APNs and store accounts (G5), merge of SDK PRs 10 and 11 then re-pin OChat, STAR-ODK PR.

### 2026-12-09 (OChat batch 2: nearby Bluetooth)
- OChat `ffbd94c` (and `cba4d55`) on `Development`:
  - `src/nearby/`: a TypeScript port of Edge.NearbySync: frame chunking and reassembly, signed v1 envelopes, ECDSA
    P-256 node identity, relay with a hop limit and duplicate suppression, and the Edge.Messaging channel packet.
  - Pairing codes exchanged in person, so a device trusts only the peers its owner paired.
  - Nearby message text is encrypted pairwise (ECDH P-256, HKDF, AES-256-GCM), so relays can't read it.
  - The `OChatNearby` Capacitor plugin: Android (Java, BluetoothGatt and GattServer) and iOS (Swift, Core
    Bluetooth). Each device is both peripheral and central on the OASIS GATT profile.
  - A Nearby tab on iOS and Android. The web and desktop builds hide it.
- Interop: OChat's `test/vectors/nearby-v1.json` is verified in .NET by `NearbyCrossLanguageVectorTests` (OASIS
  `22281d4f97`): it parses, verifies the signature and re-serialises byte for byte. Edge.NearbySync unit tests 23/23.
- Tests: OChat unit 29/29, Playwright e2e 7/7, harness 9/9, plus a nearby harness 6/6 (three phones over the loopback
  radio, a two-hop relay that can't read the message, an out-of-range send that fails, the shared vector).
- Not yet verified: the native radio code. It compiles only in CI, and CI isn't running: GitHub isn't starting any
  NextGenSoftwareUK jobs (ACTIONS-FOR-DAVID, Actions minutes). OChat's CI now runs its macOS jobs only on `main`
  and manual runs, to save minutes. Real radio behaviour needs phones (G2).
- Fixed along the way: the BLE compile job had been queued on a macOS runner since 8 Dec, so the Android compile and
  the portable tests now run on Linux (`67545cb263`).

### 2026-12-13 (follow-ups after batch 3)
- STARNET PR 1 (head 5669b155): web4-api pinned to main a1b80cd (2.4.0), notifications toggle, `public/sw.js`, Jest 8/8, production build compiled. Browser check of /messaging against dev WEB4 still open (needs a dev test avatar).
- SDK PR 13 (endpoints-coverage test: `skip` not `todo`) and STAR-ODK PR 31 merged.
- OASIS-WEB6 PR 62: push-subscription routes in the MCP route catalogue.
- Docs: Development 70ed164bd3 (STAR Web UI note now "moved to the STARNET repo and upgraded there"); master 919b82a0d2 (OASIS.MessagingPush section in OASIS_DNA_Reference.md; master's copy has no generated key index, so only the section was added).
- OChat CI red on every run: GitHub reports the jobs never start because account payments failed or the spending limit needs raising (ACTIONS G7).
