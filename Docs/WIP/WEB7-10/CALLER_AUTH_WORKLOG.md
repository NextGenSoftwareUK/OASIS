# WEB7 to WEB10 signed-in caller work log

Owner: B23 (Claude). Branch `fix/web7-10-caller-auth` in the parent repository, the Core, STAR ODK and WEB6 submodules, the
four WEB7 to WEB10 JavaScript SDK repositories and OASISDocsWebsite. Nothing is pushed yet. Work stopped on 22 December
2026 at David's request (mode change: finish the current item and report).

Goal: every WEB7 to WEB10 entry point (REST, GraphQL, gRPC, and the WEB6 MCP tools for WEB7 and WEB8) acts as the signed-in
avatar only, owner checks live in the managers and fail closed, errors are fixed messages, WEB8 relays reach public https
endpoints only, and WEB9/WEB10 status is cached. Plus the WEB4 GraphQL account surface: request limits, one account operation
per request, an explicit Avatar type, the real client address on every transport and a GraphQL second sign-in step.

## Progress

| Item | Status |
|---|---|
| Shared signed-in avatar policy for the WEB7 to WEB10 hosts (Core) | done |
| WEB7: transports bound to the caller; session and space owner checks; input bounds | done |
| WEB8: transports bound to the caller; node and link owner checks; guarded relay; listings without other owners' URLs | done |
| WEB9/WEB10: signed-in callers; cached status with one probe; no layer URLs; fixed errors | done |
| DNA key `OASIS.Web8.AllowDevelopmentMeshEndpoints` (C# default, 24 JSON copies, STAR ODK templates, reference doc) | done |
| WEB6 MCP tools for WEB7/WEB8 act as the MCP caller | done |
| WEB4 GraphQL: limits, one account operation per request, explicit Avatar type, client address, second sign-in step | done |
| Tests: WEB7/WEB8 Core integration, WEB7 to WEB10 WebAPI integration, WEB7/WEB8 harnesses, MCP and WEB4 tests | done |
| Surfaces: protos, GraphQL schemas, MCP catalog and references, API docs, docs website (SDK edits not committed) | done |
| Railway DNA key and WEB9 service credential | waiting on David (ACTIONS-FOR-DAVID) |
| Red runs on the old sources | not done (stopped) |
| WEB4 GraphQL/gRPC social and map operations bound to the caller | not done (stopped) |

Done: 9/12.

## Open items

- WEB9 status metrics (WEB8 node count, WEB6 agent count) need a read-only service identity that WEB6 and WEB8 accept; until
  then the report has reachability and response time only. Decision requested in ACTIONS-FOR-DAVID.
- WEB8 node listings are not paged yet (each avatar is capped at 50 nodes).
- WEB6 `FAHRNManager` cross-layer hints call WEB9 `/v1/singularity/status` and WEB7
  `/v1/symbiosis/sessions/{id}/intention-state` without the caller's token; the WEB7 route does not exist and the WEB9 reply
  has no `web4StorageDegraded` or `degradedProviders` fields, so both hints always fall back to their defaults. Needs the
  caller's bearer forwarded and the real routes and reply shapes (WEB6 owner).
- The parent's WEB6 Postman collection is older than the pinned WEB6 controllers (four descriptions differ); left for the WEB6
  owner, who will regenerate it with the next WEB6 pin.
- Docs are committed on the work branch only; they go to Development and master when the branch lands (no pushes in this task).
- Not done when work stopped: the red runs (old sources with the new tests); committing the WEB7 to WEB10 SDK edits
  (generator fixes, regenerated docs, README notes, the WEB7 startSession example and smoke test) after a visible node test
  run; the WEB4 GraphQL and gRPC social provider, social feed, share, map nearby, visit, visit history and map stats
  operations still take the avatar id from the request instead of the signed-in caller.
- Two WEB4 unit tests fail on this branch's base and are already fixed on the integration branch (commit 60e201fd0a):
  `AccountSurfacePolicyTests` (gRPC register as a Wizard) and `OidcSignInChecksTests` (code exchange refresh token).

## Entries

### 2026-12-21

- Core: `SignedInAvatarAccess` authorization policy (default and fallback) for the WEB7 to WEB10 hosts; `/` and `/health` stay
  anonymous, Swagger stays public. `NativeConnectionGuard` gained per-host overloads (allow private addresses only when the DNA
  says so) and a guarded handler that does not follow redirects.
- WEB7: REST, GraphQL and gRPC act as the signed-in avatar; the AvatarId header and query value are no longer read, GraphQL
  `avatarId` arguments are deprecated and ignored, proto field 1 is reserved. Sessions belong to their starter, spaces to their
  creator and members; other avatars get "not found". Signal batches (32 samples, 8192 finite values each), channel names and
  space names are bounded; the audit log keeps the newest 100 entries and counts the rest.
- WEB8: nodes belong to the registering avatar; heartbeats, links from a node and sends from a node need its owner; a node stored
  without an owner is nobody's (it can still be a route target, it is listed without URL and owner, and nobody can change it or
  send from it). Links are written on the caller's side; the reverse edge only when the caller owns both nodes. Endpoint URLs
  must be public https; relays re-check the stored URL, do not follow redirects and time out after 10 s.
- WEB9/WEB10: signed-in callers only; status cached for 15 s with one probe in flight; layer URLs removed (GraphQL `baseUrl`
  deprecated and null, proto field 2 reserved); the WEB6/WEB8 metric calls removed (they need a service identity).
- WEB4: GraphQL request limits in `GraphQLRequestLimits` (depth 16 outside introspection, 512 fields, 20000 nodes, 40000 tokens,
  cost 1000/1000, no batching); one public account operation per HTTP request; `Avatar` binds its fields explicitly and adds
  `mfaRequired`/`mfaChallengeToken`; new public `authenticateMfa` mutation; REST, GraphQL and gRPC sign-in record the connection
  address through `Security/ClientAddress` (the forwarded-headers middleware resolves the proxy chain).
- SDKs: generator fixes (CRLF summaries, `health()` kept in the generated types, a `[FromBody]` collection is sent as the raw
  array), regenerated docs, README notes on the signed-in avatar, corrected WEB7 sample shape and WEB8 example endpoints.
- Clean-up: the temporary SDK generator junctions removed; build and test outputs of the new projects removed.

### 2026-12-22

- Tests (Release, through the shared build slot): WEB7 Core unit 12/12, Core integration 8/8, WebAPI integration 15/15;
  WEB8 Core unit 7/7, Core integration 11/11, WebAPI integration 14/14; WEB9 Core unit 7/7, Core integration 1/1, WebAPI
  integration 7/7; WEB10 Core unit 3/3, Core integration 1/1, WebAPI integration 7/7; MCP tool tests 48/48 (with the two
  new WEB7/WEB8 caller tests); WEB7 and WEB8 harnesses passed. WEB4 unit tests: 1833 passed, 165 skipped, 5 failed in the
  full run; three were the new GraphQL tests (fixed: a per-request context accessor in the test, a chain of distinct
  types for the depth check, introspection on as in Startup; now 7/7), two are the base-branch failures noted above.
- Fixes found by the new tests: the test hosts set the DNA on/off switches to a provider name (boot failed, so storage
  calls returned 500); WEB7 gRPC returned a different fixed text for ids that do not parse; the WEB8 test listener awaited
  inside a lock; the test hosts now allow enough requests per address for a test class.
- Commits: parent `8e6ea4214c` (API docs), `b3574f8171` (WEB7 gRPC text), `49d3b946d4` (test projects), `acf4d11b8d`
  (WEB6 pin), `dc6e57636d` (WEB4 GraphQL); WEB6 `fed74bbeb7`; OASISDocsWebsite `365ac5c5fd`.

### 2026-12-22 (round 2, Sonnet session)

- SDKs: the WEB7 to WEB10 generator fixes, regenerated docs, README notes and the WEB7 `startSession` example and smoke test are committed on `fix/web7-10-caller-auth` in each SDK worktree, after a visible node test run (WEB7 11/11, WEB8 11/11, WEB9 7/7, WEB10 7/7). WEB7 `31b04aa`, WEB8 `ad82472`, WEB9 `0633474`, WEB10 `c37b453`.
- WEB4 GraphQL and gRPC social provider, feed, share, nearby, visit, history and stats operations are bound to the signed-in avatar on the pipeline branch `fix/pipeline-and-realtime` (`AuthenticatedRequestAvatar.IsCaller`, `GraphQlCaller`, `RpcCallerOnlyTests`), not here, so the two branches do not edit the same resolvers. Merge that branch with this one.
- Still open: the red runs on the old sources; WEB6 `FAHRNManager` cross-layer hints (needs a decision on forwarding the caller's bearer or a WEB9 service identity, and the WEB9 reply has no degraded fields to read); FB-RPC-5 (HyperDrive command executor trusts avatar id and values named by a queued command: needs commands signed by the owner's authority at enqueue and checked at execution, a crypto design for an Opus review).

### 2026-12-22 (round 3, Sonnet session)

- WEB6 `FAHRNManager` cross-layer calls now forward the signed-in caller's bearer token (decision from the Tech Lead: each layer authorises the real avatar; no WEB9 service identity). New `CallerCredentials` holds the validated token for the request; the host sets it after the JWT/API-key middleware. With no token or no layer address no call is made. The WEB9 reply is read in its real shape (`layers[].layerName/isReachable`; WEB4 unreachable means storage degraded); the never-returned degraded-provider list is removed. The WEB7 session is read from the `result` of its OASISResult reply. The WEB9 snapshot cache is per avatar. WEB6 commit `13ffb9d`, 4 new tests (`FahrnCrossLayerCallerTests`) pass.
- Still open here: the red runs on the old sources; FB-RPC-5 (HyperDrive command signing, crypto design for the Opus review).


## 22 December 2026 - Sonnet 5.5 (Claude): FB-RPC-5, client inventory grants take plain fields only

- Enqueue was already bound to the signed-in avatar (request and operation avatar ids must equal the authenticated one). The real gap was self-grant: the hosted-sync InventoryItem command and POST avatar/inventory took NftId, GeoNftId, rarity and value from the caller's own payload.
- Decision (Tech Lead): A2 plus D. New `InventoryClientGrantPolicy` refuses NftId, GeoNftId, Rarity, a non-zero Value (also the OurWorld.Value property) and a Quantity outside 0 to 1000, with error code INVENTORY_CLIENT_FIELD_REFUSED (HTTP 400 on the route, a rejected command outcome on the executor); nothing is stripped silently. The hosted command worker checks the policy at start and throws if it would accept a forged field (D). B (signed commands) dropped: it would sign what the owner's own client sent.
- ODOOM and OQuake clients: `ogengine_add_item` posts only Name, Description, HolonType and MetaData (GameSource, ItemType, CrossGameItem) to /api/inventoryitems, a different route; nothing there sends NFT links, rarity or value, so no client change is needed. NFT-backed pickups go through the GeoNFT collection command.
- Tests: `InventoryClientGrantPolicyTests`.
- Follow-up A1: derive name, type, rarity and value from a catalogue item (InventoryItemManager.LoadAsync) and take only Quantity from the caller, once the offline games' items are confirmed to exist in the catalogue.

## 23 December 2026 - Atlas (Claude): A1, catalogue-derived inventory items (additive)

- Optional `catalogueItemId` on POST avatar/inventory (query), the hosted-sync InventoryItem command and the MCP `web4_avatar_inventory_add_item` tool. The server derives every field from the STARNET inventory catalogue item; the caller supplies only Quantity (0-1000) and Stack; any other field is refused (`INVENTORY_CATALOGUE_FIELDS_REFUSED`). NFT-backed catalogue items are refused. The plain-field path stays for items not in the catalogue, with the A2 restrictions.
- The policy and catalogue rules moved to Core (`Objects/Avatar`) so MCP enforces the same ones. The MCP tool had no restrictions before; it now applies them.
- GraphQL and gRPC pass query arguments through their generic dispatcher, so the generated files need no change. Postman, Avatar API doc and Edge sync doc updated.
- Verified: WebAPI UnitTests 20/20 (catalogue and client-grant policy) before the move to Core; the move and the MCP change are left to CI (one local build allowed).

## 23 December 2026: WEB7 Ephemeral sessions store no signal-derived data (Atlas (Claude))

- Submitting signals to an Ephemeral session now computes the state, keeps it in memory and writes nothing. Get, end and the collective field read it from memory; a value stored earlier is never returned.
- Effects: the state is lost on restart or after an hour idle; the audit log records the batch count at the end instead of one line per batch.
- Tests: `EphemeralSession_StoresNothingDerivedFromTheSignal`; the audit cap tests now use a Permanent session.
- CI: new workflow `web7-integration.yml` runs the WEB7 integration tests (none ran in CI before). Not compiled or run yet.
- Open: purge of what is already stored (dry run first, needs David).
