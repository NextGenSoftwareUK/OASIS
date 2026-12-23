# Pipeline and realtime fixes - work log

Branch `fix/pipeline-and-realtime` (parent repo and the Core, WEB6 and STAR ODK submodules). Owner: B22b (Claude).

## Progress

Items done: 8/8 (code committed on the branch; every new test red on the old code and green on the branch; not pushed or merged).

| # | Item | Status |
|---|---|---|
| 1 | Forwarded headers trusted only from proxy networks in the DNA; one shared helper for WEB4-WEB10 and STAR; no X-Forwarded-Host; WEB6 URL for CQL ask from DNA/env | done |
| 2 | One client address helper; raw X-Forwarded-For readers removed | done |
| 3 | Calling app resolved once from id and key; sealing, purge, access log and purge audit read only that | done |
| 4 | Messaging realtime: presence and typing limited to shared conversations, sockets end with their session, ticket and socket caps, upgrade behind the rate limiter | done |
| 5 | Map visits score once per avatar, location and season; daily board cap; purpose limit; location by id | done |
| 6 | Social provider token only in the body and never returned | done |
| 7 | Map catalogue rows are system records; a bad row is skipped and reported | done |
| 8 | Map history and stats only for the manager's own avatar | done |

## Railway / DNA values for David

| Key in `OASIS_DNA_JSON` | Value | Where |
|---|---|---|
| `OASIS.Security.TrustedProxyNetworks` | default `["10.0.0.0/8","172.16.0.0/12","192.168.0.0/16","100.64.0.0/10","fc00::/7","127.0.0.0/8","::1/128"]`; no change needed, narrow after confirming the edge range | every service (WEB4-WEB10, STAR) |
| `OASIS.Web6.Web6BaseUrl` | dev: `https://dev.api.web6.oasisomniverse.one`; staging: the staging WEB6 URL; live: default `https://api.web6.oasisomniverse.one` (unless `OASIS_WEB6_BASE_URL` is set) | WEB4 |
| `OASIS.Competition.MaxScoreGainPerDay` | `500` (default; `0` turns the cap off) | WEB4 (and any host running CompetitionManager) |

## Entries

### 21 December 2026 - item 1, forwarded headers

- New Core helper `Services/Hosting/TrustedProxyForwarding.cs` (`UseOASISForwardedHeaders`, `CreateOptions`, `ClientAddress.Of`). It trusts `X-Forwarded-For` (right-most entry only) and `X-Forwarded-Proto` only from `OASIS.Security.TrustedProxyNetworks`; `X-Forwarded-Host` is never honoured; an invalid CIDR stops start-up.
- Wired with one line in WEB4 `Startup.cs`, WEB6, WEB7, WEB8, WEB9, WEB10 and STAR WebAPI `Program.cs`. The old WEB4 options method, the WEB6 options block and the STAR `Configure<ForwardedHeadersOptions>` block are gone.
- `CqlTextMiddleware.Web6BaseUrl` now takes the DNA (`OASIS.Web6.Web6BaseUrl`) or `OASIS_WEB6_BASE_URL`, never the request host.
- DNA: two new keys in `OASISDNA.cs` with typed defaults, added to all 24 JSON copies (Default, Development, the native and ONODE harnesses, 18 provider harness copies and the two STAR ODK templates); key index regenerated; per-key docs in `Docs/Devs/OASIS_DNA_Reference.md`. `OASIS_DNA_SYSTEM.json` is encrypted and was not changed (needs its key).
- ACTIONS-FOR-DAVID entry PIPELINE-TRUSTED-PROXIES-2026-12-21: confirm the Railway edge address range from a request log.
- Tests (WAPI unit tests): `ForwardedHeadersTrustTests`, `ForwardedHeadersHostWiringTests` (7 hosts). Red on the old code: 12 of 12 failed (public caller took the forwarded address, X-Forwarded-Host changed the host, the WEB6 address followed the host, no host used the shared helper).

### 21 December 2026 - items 2 to 8

- Item 2: every client-address reader (sign-in, refresh, revoke, MFA second step, sandbox, HoloNET sandbox, access log, rate limiter) uses `ClientAddress.Of`; the two private `X-Forwarded-For` readers are deleted. Test `ClientAddressTests.No_WebAPI_code_reads_the_X_Forwarded_For_header_itself` (red: 3 raw readers found; green). The "6.6.6.6, 10.0.0.1 through a known proxy stores 10.0.0.1" case is `ForwardedHeadersTrustTests.Behind_a_trusted_proxy_the_real_client_and_scheme_are_used`.
- Item 3: `VerifiedAppIdentityMiddleware` checks `X-OASIS-App-Id` with `X-OASIS-App-Key` and stores only the verified id in `OASISRequestContext.AppId`; `HolonSealing.CurrentAppId` is now that same value. Access log and purge audit read it. Tests: `VerifiedAppIdentityPipelineTests.A_read_with_an_unverified_app_header_is_logged_with_no_app`, `PurgeCallerAppTests.A_purge_request_with_only_the_app_id_header_is_audited_with_no_app` (both red, then green) and `VerifiedAppPurgeSchedulingTests` (header only: nothing scheduled under the app; wrong key: nothing; right key: scheduled).
- Item 4: realtime hub rewritten (presence and typing need a shared conversation; ticket carries the session and the socket closes when it ends; 5 unused tickets and 10 sockets per avatar; expiry-ordered tickets; per-connection typing throttle); socket upgrade moved behind the rate limiter. Tests: `MessagingRealtimeAccessTests` (presence of a stranger, socket closed after the session ends, ticket cap: red, then green; socket cap and partner presence added), `MessagingRealtimeHubTests` updated.
- Items 5, 7, 8 (MapManager): catalogue locations are written only through the system-record path (`SaveLocationAsync`; Core `SystemHolonWrites` owns `OASIS.MapLocation`, `OASIS.MapVisit`, `OASIS.MapVisitScore`), so an ordinary save cannot plant one; search skips a malformed row and lists it in a warning; a visit looks the location up by id; purpose is at most 200 characters (and `[RequestSizeLimit(4096)]` on the route); a location scores once per avatar per season period through one revision-checked claim record per avatar and location; `CompetitionManager` caps gains at `OASIS.Competition.MaxScoreGainPerDay` per avatar, board and UTC day (karma boards exempt); visit history and stats refuse another avatar's id. `MapVisitStorageTests` no longer skips silently behind an environment variable. Tests: `MapVisitRulesTests` (6 tests, all red then green).
- Item 6: `POST api/social/register-social-provider` takes a JSON body (`RegisterSocialProviderRequest`); `SocialManager` hands out copies with the token replaced by `********` (REST, GraphQL, gRPC and MCP all go through it) and replaces an earlier registration of the same provider. The controller's silent test-data fallback is removed. Tests: `SocialProviderTokenTests` (query-string token refused and not stored; list never contains the token; both red, then green). Per-avatar encrypted token storage is out of scope: providers are only held in memory today, so there is nothing stored to encrypt yet.
- Surfaces: Postman generator and collection, `Docs/Devs/API Documentation/WEB4_OASIS_API_Documentation.md`, WEB6 MCP tool descriptions and the three MCP catalogue copies, `WEB6_MCP_Tool_Reference.md`, the WEB4 npm SDK (`endpoints.json`, a wire test and a docs note, on its own `fix/pipeline-and-realtime` branch). Routes did not change, so the route catalogues stay as they are. The docs and learn websites have no page for these routes.
- Green run: 177/177 related WebAPI unit tests passed (forwarded headers, client address, verified app, purge, access log, messaging realtime, map visits, social, MFA app scope, CQL text, sandbox renewal, JWT, competition, sealing).
- Found while building every affected host: Core no longer built for netstandard2.1 (two files used `SHA256.HashData` and `Convert.ToHexString`, missing on that target, since 13 and 20 December). Fixed with `SHA256.Create().ComputeHash` and `BitConverter`, same values; Core now builds for both targets. WEB6, WEB7, WEB8, WEB9, WEB10, the STAR WebAPI and the WEB6 MCP tools all build with the shared forwarded-headers helper.
- Found in the wider final run: `OidcSignInChecksTests.Exchanging_a_code_issues_a_new_hashed_refresh_token_and_never_the_stored_one` failed on the base too (Core started hiding auth details on load by default on 14 December, the same day the test was written, so the reload returned no refresh tokens). The test now loads with `hideAuthDetails: false` to read the stored credentials; 97/97 OIDC and holon-access tests pass.
- Final run: 337 related WebAPI unit tests, 335 passed and 2 skipped (`CqlGOMapRouteHttpTests` and `CqlMapLibreStyleHttpTests`, gated on the reviewed public Mongo native CI environment), then the OIDC fix above; WEB4 SDK tests 14/15 passed, 1 skipped (`endpoints-coverage` needs `OASIS_CONTROLLERS_DIR`).
- Open: GraphQL and gRPC take the avatar id for social providers and map history/stats as an argument instead of the signed-in caller (left to the RPC owner). `OASIS_DNA_SYSTEM.json` is encrypted and not updated. Nothing is pushed.

## 22 December 2026 - round 2, FB-PIP-1 (Sonnet session)

- Problem: `OASIS.Web6.Web6BaseUrl` defaulted to the live WEB6 address, so a dev or staging WEB4 whose DNA did not name its WEB6 sent CQL drafts and the caller's bearer token to production WEB6.
- Fix: the typed default is now empty. `CqlTextMiddleware.Web6BaseUrl` returns empty when neither `OASIS_WEB6_BASE_URL` nor the DNA names an address, and the ask route answers 503 `CQL_ASK_NOT_CONFIGURED` without sending anything. The shipped `Default/OASIS_DNA.json` still names the live address, and `OASIS_DNA.Development.json` the dev one.
- Needs before deploy: every environment's live DNA (`OASIS_DNA_JSON` on Railway) must hold `OASIS.Web6.Web6BaseUrl`: live `https://api.web6.oasisomniverse.one`, dev `https://dev.api.web6.oasisomniverse.one`, staging its own. Until set, "ask" answers not configured; writing and running CQL is unaffected. DNA key set unchanged (24/24 copies match), so only the values matter.
- Test: `Web6AddressComesFromTheDna` now expects an empty address when none is configured (red on the old default). CqlText tests 23/23.
- Docs: DNA reference and `CQL_WEB4_AND_STAR_CLI.md` list the new default and the 503 code.
- Also: the worktree had the whole `DenoDeployOASIS` provider folder deleted (uncommitted); restored from HEAD, it broke the build.
- Open: FB-PIP-2 to FB-PIP-16 and the GraphQL/gRPC `avatarId` items (report section 2.4).

## 22 December 2026 - round 2, FB-PIP-2 (Sonnet session)

- Problem: a map score record's id was a plain hash of the avatar and location ids, both public. Anyone could save a record at that id first (Data API saves may choose the id), and the victim's visits then scored 0; the system also wrote into a record an ordinary caller owned.
- Fix (ONODE Core): the id is now an HMAC-SHA256 of avatar and location keyed with `OASIS.Security.SecretKey`, so it cannot be computed outside the server; the decide step accepts a stored record only if it is an `OASIS.MapVisitScore` created by this avatar for this location, and refuses anything else with `MAP_SCORE_RECORD_FOREIGN`. A missing secret fails the visit score (never a fixed key). Rotating the secret orphans old score records, so the next visit per location can score once more; accepted.
- Not done: the general guard in `UpdateSystemRecordAsync` (fix 1 of the review) because older records (store upgrade) legitimately carry no reserved marker; `MessageSendQuota` keeps its own marker check.
- Test: `A_record_planted_at_the_old_predictable_id_does_not_stop_the_victim_scoring` (red on the old derivation, green now); map tests 8/8 with the test DNAs given a secret.

## 22 December 2026 - round 2, FB-PIP-3 (Sonnet session)

- Problem: one unanswered message made the sender a conversation partner for good, so the sender saw the recipient's presence and typing; and the presence lookup ran only when a requested avatar was online, so its timing and errors showed who was online.
- Fix (Core): the direct conversation record keeps which sides have sent a message (`SentByIds`, `conversationSender:` keys; the creator counts as having sent the first, so older records keep working). `GetConversationPartnersAmongAsync` counts a direct partner only when both have sent. Realtime hub: `PresenceAsync` runs the partner lookup once for every requested id before looking at who is online.
- Tests: `MessagingPartnerRuleTests` against a real SQLite store (one unanswered message is not a partner; both sides sent is), and `The_partner_lookup_runs_the_same_whether_the_stranger_is_online_or_offline`. Messaging tests 81/81.
- Note: Core unit tests on this branch alone show 2 failures in the avatar sign-in tests (AvatarAccountFlowTests, SignInAndRefreshStillSucceedWhileTheirRepliesStayHidden). They are not in the code changed here; integration/audit3-fixes already carries the test fixes (60e201fd0a, 44c6cf5916) for the combined branches, where Core passes 6122/0.
- Open: FB-PIP-4 to FB-PIP-16 and the GraphQL/gRPC `avatarId` items.

## 22 December 2026 - round 2, section 2.4 (Sonnet session)

- PIP-8: `TrustedProxyForwarding.TrustedNetworksOf` throws when no DNA is loaded or `Security.TrustedProxyNetworks` is `null` (a host never starts trusting nothing or everything by mistake); a missing Security block uses the defaults, an empty list trusts no proxy.
- PIP-9: tests check the host sources run forwarded headers before the rate limiter, JWT and API-key middleware, and cover the DNA cases above.
- PIP-7: every direct read of `RemoteIpAddress` (OIDC controller, WEB6 to WEB10 and STAR rate-limit partitions, WEB6 MCP call authorisation, STAR controller and GraphQL mutations) now goes through `ClientAddress.Of`; `ClientAddressTests` scans all hosts so a new direct read fails the build.
- PIP-10/13: the social feed and share use only the signed-in avatar's own providers (copy under lock); provider listings mask every settings value, not only the token.
- PIP-6: `MapManager.SaveLocationAsync` is for Wizards only (`CatalogueWriterCheck`, default loads the stored avatar and requires the Wizard type), so an ordinary avatar can no longer replace the shared catalogue.
- PIP-5: a realtime socket closes at the `exp` of the access token it was opened with (policy violation close), as well as when its session ends.
- GraphQL and gRPC: the social provider, feed, share, nearby, visit, history and stats operations now require the avatar id to be the signed-in avatar (`AuthenticatedRequestAvatar.IsCaller`, `GraphQlCaller`); `RpcCallerOnlyTests`.
- PIP-15: the duplicated summary on `CompetitionSettings`/`Web6Settings` in `OASISDNA.cs` is fixed. PIP-4: the Railway header check was added to ACTIONS entry PIPELINE-TRUSTED-PROXIES-2026-12-21.
- Open: PIP-11 (bounded visit storage and paging), PIP-12 (pass the resolved app on instead of repeat lookups), PIP-14 (per-instance caps are per WEB4 instance; matters only when scaled out).

### 2026-12-22 (round 3, Sonnet session): Opus review items L1 and M3

- L1: `MessagingRealtimeHub.IssueTicket` refuses a session token with no `exp` (code `REALTIME_TOKEN_WITHOUT_EXPIRY`), so no socket can outlive a token with no expiry. Test added; the existing test principals now carry `exp`.
- M3: map visit score record ids come from a new DNA key `OASIS.Security.RecordIdKey` (HKDF purpose key, static `HMACSHA256.HashData`), not the JWT `SecretKey`, so rotating the JWT secret no longer orphans score records or resets the caps. New typed default (empty) in `SecuritySettings`, the key added to all 24 DNA copies (`check_dna_key_sync.py` 24/24) and to the STAR ODK DNA templates (STAR ODK commit `511dd96`), key index regenerated. With no `RecordIdKey` set map visit scoring refuses to record (no fallback to the JWT secret). 3 new tests (`MapVisitScoreIdTests`). ONODE Core `e95820a`, parent `cf022b3ff8`.
- Needs David before deploy: add `OASIS.Security.RecordIdKey` (a long random value, not rotated with the JWT key) to `OASIS_DNA_JSON` on Railway for WEB4 dev, staging and production. Until it is set, visiting a map location is not scored. Existing score records were keyed by the JWT secret; they are orphaned once, then the new key is stable (one-time cap reset).

### 2026-12-22 (round 3): FB-PIP-11, 12, 14 not built yet, with the design each needs

- FB-PIP-11 (map visit history and stats load every visit; storage grows): FIXED (22 Dec). A visit is now one row per avatar, location and UTC day (id from `OASIS.Security.RecordIdKey`, revision-checked update) with a `visitCount`; repeat visits raise the count, so stored rows are bounded by locations seen times active days. History rows carry `Count`; stats sum the counts. Rows saved before this read as one visit. Real SQLite test: three same-day visits are one row, count 3, stats 3 (MapVisit filter 14/14). Not done: the Data API still has no paged parent load, so a very old avatar with years of daily rows still loads them all; that needs paging in Core.
- FB-PIP-12 (app-credential lookups) and FB-PIP-14 (realtime caps are per instance): the per-instance caps need a shared counter holon with an expiring claim (the same pattern as `HolonManager.TakeExpiringClaimAsync`), so they follow the H2 holon work rather than a new store.


## 22 December 2026 - Sonnet 5.5 (Claude): FB-PIP-12 done, FB-PIP-14 recorded

- FB-PIP-12: `VerifiedAppIdentity.VerifyOncePerRequestAsync` looks the app account up once per request and keeps the answer (including "no such app") in `HttpContext.Items`, keyed on the id and key headers, so a changed credential is never answered from it. The middleware, `LocalUsageReservationAuthority` and `SubscriptionController.ResolveAppAsync` share it; a metered request now reads the app account once, not two or three times. Test: `MfaAppScopeTests` (58/58 in the app-account filters).
- FB-PIP-14 (per-avatar realtime caps are per instance, Info): not changed. It matters only when WEB4 runs more than one replica. A real fix needs a shared counter holon with an expiring claim per slot (`HolonManager.TakeExpiringClaimAsync`), which costs a holon write per ticket and socket; decide when WEB4 is scaled out. Until then the effective cap is the per-instance cap times the replica count.
