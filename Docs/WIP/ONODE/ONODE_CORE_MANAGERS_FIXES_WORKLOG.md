# ONODE Core managers and ONET fixes - work log

Branch `fix/onode-core-managers` (parent repo, and the same branch name in the ONODE Core, OASIS API Core, STAR ODK and
WEB6 submodules). Builder: B25b fix builder (Claude). Local branch only; nothing is pushed or deployed from here.

## Progress

Items done: 7/7

| # | Item | State |
|---|------|-------|
| 1 | ONET node registration: who may register, which addresses, how many | Done: code, tests, DNA, docs, MCP |
| 2 | ONET connection buffers, the connect step and node log bounds | Done: code, tests, docs, MCP |
| 3 | COSMIC system objects from system records only; COSMIC writes only the caller's own holons | Done: code and tests |
| 4 | Mission completion and leaderboard from server state | Done: code and tests; one rule for David to confirm |
| 5 | Game sessions owned and kept per avatar | Done: code, tests, STAR routes |
| 6 | Seeds and Game caller identity from the manager | Done: code, tests, GraphQL/gRPC, docs |
| 7 | Interop providers and the ONET API gateway in server mode | Done: code and tests |

## 2026-12-21

### Item 1: ONET node registration

- `POST /api/v1/onet/nodes/register` needs the server's `X-ONET-API-Key` or a Wizard. A wrong key is always refused. A
  key-only registration without either works only when the new DNA switch `OASIS.ONET.AllowOpenNodeRegistration` is on
  (default off). A node address needs the key, a Wizard, or a host from `BootstrapServers`.
- The node address must be `host:port` and resolve to public addresses only (`NativeConnectionGuard`); the server
  connects to the address it resolved. A failed connection is logged; the reply carries no connection detail.
- Registrations are counted per source address (8) and in total (4096); node keys (10000), consensus members (512) and
  connected peers (512) are capped.
- Community nodes register with the bootstrap server without a key today, so the open switch exists for the bootstrap
  server. Nodes send the new `OASIS.ONET.BootstrapApiKey` as `X-ONET-API-Key` when they register an address.
- DNA: both keys added to the C# class and to every JSON copy (24/24, `check_dna_key_sync.py` OK), the key index in
  `Docs/Devs/OASIS_DNA_Reference.md` regenerated. Railway settings for David: ACTIONS-FOR-DAVID
  `ONET-NODE-REGISTRATION-2026-12-21`.
- ONET error replies no longer include exception text.
- Surfaces: WEB4 API documentation, WEB6 MCP tool descriptions and both generated tool catalogues plus the parent copy.
  The route, request and response shapes did not change, so the npm SDK, Postman and gRPC/GraphQL need no change.
- Tests: ONODE Core `ONETNodeAdmissionLimitTests`, `ONETNodeRegistrationLedgerTests`; WebAPI
  `ONETControllerRegisterNodeAddressTests` and the updated `ONETControllerRegisterNodeTests`. ONODE Core run: 20/20
  passed.

### Item 3: COSMIC system objects and COSMIC writes

- The Omniverse, MagicVerse and The Grand Simulation are found only among holons created by the OASIS system account
  (`OASIS.OASISSystemAccountId`) or a Wizard (stored role); two such copies are an error and neither is chosen
  (`SystemRecordLookup.SelectExactlyOne`). `IsSystemMultiverse` compares ids with those records, not names.
  `IsUserOwnedAsync` reads ownership from the stored record.
- COSMIC saves (`COSMICManagerBase.SaveHolonAsync`, the COSMIC update methods) go through
  `HolonManager.SaveHolonForCallerAsync`: only new holons or the caller's own, and the creator is never taken from the
  body. COSMIC deletes check the stored record's owner first (`AuthorizeHolonChangeAsync`).
- The add methods that save through the STAR object's own save path (omniverse, multiverse, universe, galaxy cluster,
  galaxy, solar system, star, planet, moon, asteroid, comet, meteroid) first run the same check through the new Core
  method `HolonManager.PrepareHolonForCallerSaveAsync`, which `SaveHolonForCallerAsync` now also uses.
- Tests: `COSMICSystemRecordAndOwnershipTests` (ONODE Core unit tests).
- Open: the typed COSMIC getters cast search results (plain holons) to the STAR interfaces, so they return null even for
  a real record; ONODE Core has no concrete COSMIC types. Needs a design decision; not changed here.

### Item 4: mission completion and leaderboard

- `MissionManager.CompleteMissionAsync` decides completion from stored state: the mission's linked quests
  (`ParentMissionId`, created by the mission's owner, not deleted) must exist and all be complete. Then it records one
  completion per avatar as a system record (`missionCompletion` entity type, written only through
  `HolonManager.SaveSystemRecordAsync`; ordinary saves of that type are refused by `SystemHolonWrites`). The score is the
  stored mission's XP plus karma reward.
- `GetMissionLeaderboardAsync` reads only those completion records (checked fields, creator equals the named avatar,
  earliest per avatar), so a completed-looking mission planted under the mission no longer appears.
- Only the mission's owner can complete it: quest progress is stored on the owner's own quests, so another avatar's
  completion cannot be derived from it.
- Behaviour change for David to confirm: a mission with no linked quests can no longer be completed (ACTIONS-FOR-DAVID
  `MISSION-COMPLETION-RULE-2026-12-21`).
- Tests: `MissionCompletionTests` (ONODE Core unit tests).

### Item 5 and 6: game sessions and seeds act only for the manager's avatar

- `GameManager` session, level, area, UI, audio, video, input, inventory, quest and karma methods refuse a call for any
  avatar other than the manager's own (`OWNERSHIP_FORBIDDEN`), unless the manager's avatar is a Wizard by stored role.
- Session, area and level state is shared by all `GameManager` instances in the process, thread-safe and keyed per
  avatar (levels by avatar and game), so one avatar's unload or end no longer clears another avatar's levels. Areas
  (256 per avatar) and levels (256 per game) are capped (`GAME_STATE_LIMIT`). `UnloadAreaAsync` and `UnloadLevelAsync`
  act on the manager's avatar only.
- Session and area holons are saved with the avatar as creator (`HolonManager.SaveHolonAsync(holon, avatarId)`), area
  holons now carry `HolonType.GameArea`, and ending a session updates only the avatar's own session record
  (`AuthorizeHolonChangeAsync`).
- STAR WebAPI games session and inventory routes now build a `GameManager` for the signed-in avatar on each request
  instead of using the shared one made for the server's own avatar; the routes and their shapes are unchanged.
- `SeedsManager` saves and reads seed transactions only for its own avatar, or any avatar when its avatar is a Wizard by
  stored role. The ONODE GraphQL and gRPC seed operations now build the manager for the authenticated caller instead of
  the avatar named in the request (the REST controller already did).
- Tests: `GameAndSeedsCallerTests` (ONODE Core unit tests).

### Item 2: ONET connection buffers, the connect step and node log bounds

- The ONET listener holds frames whose senders are not yet verified within one shared allowance of 32 MB (eight
  largest frames). A sender past it gets `ONET_BUSY` straight away; the share is returned when the frame is handled or
  the sender goes away.
- The "secure connection" step at connect only signed and checked a nonce with keys it had just made itself, and its
  per-connection sessions (a new key pair each time, never removed) were used by nothing else. It is removed, with the
  unused session encrypt and decrypt methods. Peers stay verified as before: every frame is signed with the sender's
  node key and checked on arrival, and frames to a peer are encrypted for the key whose SHA-256 is its node id.
- The node log is a thread-safe ring of the newest 1000 lines (each at most 2048 characters); the node configuration
  holds at most 256 keys.
- Tests: `ONETInboundFrameBudgetTests`, `ONODEAndONETBoundsTests` (ONODE Core unit tests).

### Item 7: interop providers and the ONET API gateway on a shared host

- New `ServerFiles.RequireLocalMode`: every interop provider and `LibraryInteropManager` cannot be created on a
  shared host (every process that did not choose local mode), so no caller's script, program, assembly or native
  library is loaded or run there; `LibraryInteropFactory.CreateDefaultManagerAsync` returns `LOCAL_MODE_ONLY`. The STAR
  CLI (local mode) is unchanged.
- `ONETAPIGateway.CallUnifiedAPIAsync` returns `LOCAL_MODE_ONLY` on a shared host before any outbound call. No API
  surface calls it.
- Tests: `InteropAndGatewayServerModeTests` (ONODE Core unit tests).

## 2026-12-22

### Verification

- Green at the branch head: ONODE Core unit tests 556/556 passed; ONODE WebAPI unit tests for ONET, seeds, API surface,
  GraphQL and gRPC 42/42 passed. ONODE Core, ONODE WebAPI and STAR WebAPI build with no errors.
- Red on the base code (the same tests against the production code before these changes): every new test that checks a
  refused or bounded case failed there, across all seven items. A few tests also pass on the base code because they check
  the allowed path (a Wizard, the owner, local mode) or guard records the base code never wrote; they stay as regression
  guards.
- Clean-up: the bin, obj and TestResults output of these builds was removed from the worktree, along with the scratch
  files.

### Open items (owned elsewhere or waiting on a decision)

- Mission rule: a mission with no linked quests cannot be completed (ACTIONS-FOR-DAVID
  `MISSION-COMPLETION-RULE-2026-12-21`). Quest completion itself is still recorded on the caller's word.
- The typed COSMIC getters return null for plain holons (see item 3); this needs a design choice.
- STAR WebAPI: the COSMIC controller sets the shared logged-in avatar per request, the STAR GraphQL COSMIC mutations
  take the avatar id as an argument, and the games CRUD routes still use the shared manager. These belong to the STAR
  WebAPI work.
- WEB6: the WEB5 game and mission MCP tools and the WEB4 seeds MCP tools build their managers from the avatar id
  argument. These belong to the WEB6 work.
- The STAR games session routes compile but have no unit test yet.
- A peer proof of key possession at connect would need a wire-protocol change on both sides; frames stay signed and
  encrypted per node key.

## 22 December 2026 - round 2, FB-OCR-1 (Sonnet session)

- Problem: a non-owner installing or downloading a published STARNET item got an error, because the counter write went through the caller-save path that refuses records the caller did not create.
- Fix (ONODE Core 19df430): the counters are now raised through `HolonManager.UpdateSystemRecordAsync`. It reads the stored record, adds the download/install amount to the `Downloads`/`Installs` counters of the stored STARNET DNA only, and saves it revision-checked, so two simultaneous installs both count. Nothing else on the record changes and the caller's copy of the record is never saved. A re-install adds 0.
- Test: `AnotherAvatarInstallingAPublishedItemRaisesOnlyItsInstallCounter` (sync and async) installs as a second avatar and checks only `Installs` changed. Red on the old code ("Forbidden. You do not have permission to update this holon"), green now. The in-memory store fixture (`StarnetTestManagers`) now keeps a provider revision per record and supports the conditional write, like a real provider.
- Verification: ONODE Core unit tests 558/558.
- Railway pins moved with the gitlink (`sync_railway_dependency_manifest.py`, validated with `--require-gitlinks`); the WEB6 and other pins that lagged the gitlinks moved too.
- Open: FB-OCR-2 to FB-OCR-13 and the builder's follow-ups (report section 2.5).

## 22 December 2026 - ONET node registration and inbound frames (Sonnet 5.5 builder)

- Node address registration now needs the ONET API key or a Wizard; the bootstrap-host exemption is removed. A node key registered during the call is removed again when the address signature or the dial fails, and the per-source slot is released.
- `ConnectToNodeAsync` enrols a peer (connected set, routing, consensus) only after it answers at its address with the key whose SHA-256 is its node id, also when the key was already registered.
- Unverified inbound frames: one source address may hold at most 8 MB of the shared 32 MB allowance.
- Tests: `ONETPeerEnrolmentTests` (3), bootstrap-host-any-port and key-removal tests in `ONETControllerRegisterNodeAddressTests`, `ONETInboundFrameBudgetTests` (per-source). ONET Core tests 123/123, ONET controller tests 38/38.
- Open: read the signed header before reserving the frame body and a minimum byte rate (rest of FB-OCR-3).

- FB-OCR-4 (address contacted during registration): covered by the FB-OCR-2 change (enrolment needs a successful `ONET_KEY` exchange with the pinned address). The registration docs (`WEB4_OASIS_API_Documentation.md`, `OASIS_DNA_Reference.md` `AllowOpenNodeRegistration`) now say so and no longer mention the bootstrap-host exemption.
- FB-OCR-3 rest: a frame is now read in 64 KB chunks and only bytes that arrived are counted against the allowance (a sender that declares 4 MB and sends nothing holds nothing); a body slower than 256 KB/s after a 1 s grace is dropped with `ONET_FRAME_TOO_SLOW`. The signed header cannot be read first because the signature covers the whole sealed message in the current wire format; counting received bytes removes the cost the header-first read was meant to avoid.

- FB-OCR-5: registration ledger entries count for 24 h only, and an IPv6 caller is counted by its /64; the key table makes room by dropping the oldest remote key that is unused (no connected peer) and older than 24 h; frame-carried keys are registered only for connected peers. Also fixed `RemoveNodePublicKey`, which compared the key's private part to null instead of empty. Tests in `ONETNodeRegistrationLedgerTests` (ONET Core tests 129/129).

- FB-OCR-6: `LoadAreaAsync` and `LoadLevelAsync` refuse a game the avatar cannot load (no game, or unpublished and not theirs); the area slot is taken under one lock before the holon is saved (and given back if the save fails), so concurrent loads cannot pass the 256 cap; `UnloadAreaAsync` removes the area holon; levels are capped at 256 across all of an avatar's games (`MaxLoadedLevelsPerAvatar`). Tests in `GameAndSeedsCallerTests` (game fixture now stores published games and supports delete; runs in the default HyperDrive mode, which applies the owner/published visibility rule). ONODE Core unit tests 573/573.

## 22 December 2026: FB-OCR-7 to FB-OCR-12 (Sonnet 5.5 builder)

- **FB-OCR-7:** ONET peer addresses are resolved with `NativeConnectionGuard.ResolveStrictlyPublicAsync`, which never honours the native-import private-address switch. `IsPublicAddress` now treats NAT64 (`64:ff9b::/96`), 6to4 (`2002::/16`) and IPv4-compatible (`::a.b.c.d`) addresses as the IPv4 address they carry. Tests in `NativeConnectionTests` (51/51).
- **FB-OCR-8:** `ProcessExecutionHelper.ExecuteScriptFunctionAsync` returns `LOCAL_MODE_ONLY` on a server and `DetectRuntime` starts nothing there. Test in `InteropAndGatewayServerModeTests`.
- **FB-OCR-9:** not changed. The review marked it plausible, and it needs live STAR objects with cores. The fix is to save COSMIC adds through one checked save path; left open for the STAR objects work.
- **FB-OCR-10:** a record created by the system account wins over Wizard-created copies of the same name, so a Wizard's test record cannot break the lookup. Test added.
- **FB-OCR-11:** per-player quest progress is a design decision; added to ACTIONS-FOR-DAVID.
- **FB-OCR-12:** `POST network/connect` resolves and pins a public address like registration, and the reply no longer carries exception text. Two tests added.
- ONODE Core.UnitTests 575/575; WebAPI ONET tests 42/42.
- **Builder follow-ups left open (22 December):** (1) STAR WebAPI caller identity: `STARControllerBase.EnsureLoggedInAvatar` already writes the request-scoped `OASISRequestContext` (AsyncLocal), but 108 call sites still depend on `AvatarManager.LoggedInAvatar` falling back to a static; removing that fallback and passing the caller id into every STAR object save is a STAR-wide change that needs its own batch with the STAR object model, and the GraphQL `avatarId` arguments and `_starAPI.Game` routes go with it. (2) COSMIC typed getters returning null for plain holons, the missing STAR games session route tests, and the WEB6 MCP game, mission and seeds tools building managers from the `avatarId` argument are also open for that batch. (3) The ACTIONS entry `MISSION-COMPLETION-RULE-2026-12-21` now records the decision.
