# OIDC sign-in hub, scopes and token signing: work log

Branch `work/oidc-hub-signing` (OASIS, and the same branch name in the STAR ODK, Core and WEB6 submodules and in the
WEB4 npm SDK and docs-site worktrees). Built by the OIDC builder (Claude). Local only: nothing is pushed.

## Progress

| # | Piece of work | State |
|---|---|---|
| 1 | Hub-only CORS chosen by endpoint, JSON mode only for the hub, DNA list handling, `HubOrigins` empty by default, docs | done |
| 2 | Scopes per client, tokens marked with their client, first-party tokens only at authorize, refresh bound to client and scope, S256 PKCE for every client | done |
| 3 | `GET /oauth/authorize/client` (what the hub shows before the avatar approves) | done |
| 4 | RS256 signing keys, ID token, JWKS, discovery, issuer only from configuration | done |
| 5 | API surfaces: SDK, Postman, MCP list, docs site, harness and end-to-end test | done |

Done: 5/5.

## Open items

- SDK `endpoints.json` drift outside OIDC (Keys private WIF routes, messaging group invitations, NFT file import and export): 8 missing, 5 stale; owned by those areas.
- Deployment settings for each environment with OIDC on: ACTIONS-FOR-DAVID `OIDC-SIGNING-KEYS-2026-12-21`.
- Not OIDC: `AccountSurfacePolicyTests.GrpcRegisterStoresOnlyATypeTheCallerMayChoose(Wizard, ...)` fails on the base too; handed to the coordinator.

## Entries

### 2026-12-21 - Piece 1: the sign-in hub's CORS and JSON mode

What changed:

- `/oauth/authorize` names its CORS policy (`[EnableCors("OidcHub")]`). Startup applies an endpoint's own named policy, so
  the hub-only policy covers `/oauth/authorize/`, `/OAUTH/AUTHORIZE/` and every other spelling the router maps to the
  endpoint. Endpoints with an unnamed `[EnableCors()]` (Karma, Search) keep the global policies.
- JSON mode (`{ "redirect_url": ... }`) only when the `Origin` is exactly one of `HubOrigins` and the parsed `Accept`
  header prefers `application/json`; every other request gets the 302. Every answer has `Cache-Control: no-store` and
  `Vary: Accept, Origin`.
- `HubOrigins`, `Clients` and `Clients[].RedirectUris` are replaced, not appended, when the DNA is read
  (`ObjectCreationHandling.Replace`), so `[]` in a DNA file now really means none.
- `HubOrigins` defaults to `[]` in the C# class and in all 24 DNA copies (22 in this repo and the 2 STAR ODK templates,
  which lacked the key). Unusable entries are logged at startup and ignored.
- Docs: the DNA reference row and key index, the SSO guide (Option B and the hub section) and `Docs/HerzID-Integration.md`
  now say a browser application calls `/oauth/authorize` through the hub or its own backend, never from its own origin.

A POST to `/oauth/authorize` has no endpoint, so its preflight is answered by the global policy; the POST itself gets 405
and never a code. The test checks that instead of the preflight headers.

An existing test (`Exchanging_a_code_issues_a_new_hashed_refresh_token_and_never_the_stored_one`) read the avatar with the
default load, which hides refresh credentials, so it failed on the base commit too; it now loads with auth details.

Tests (unit test project, Release, filter `FullyQualifiedName~.Oidc|FullyQualifiedName~SandboxSessionRenewalTests`):
green 157/157 passed. The run of the new tests against the previous code was stopped by a session restart; its
counts are recorded in the piece 2 entry.

Still open: pieces 2 to 5.

### 2026-12-21 - Piece 1: counts against the previous code

The piece 1 tests run against the production files of the commit before piece 1 (the test hosts patched only so they
compile there): 147 tests, 117 passed, 30 failed. All 30 failures are in the new or changed classes
(`OidcAuthorizeJsonTests` 14, `OidcHubCorsPipelineTests` 13, `OidcDnaSettingsTests` 3); every other OIDC class passes.

### 2026-12-21 - Piece 2: scopes per client and tokens marked with their client

What changed:

- `Clients[].AllowedScopes` (default `openid profile email`). The grant is the requested scopes the client is allowed;
  a scope OASIS does not know, or none the client is allowed, is refused with `invalid_scope`. The settings check at
  startup names allowed scopes that never work. The scope and the nonce travel with the code and the refresh token.
- The full WEB4 session token is returned only when the grant includes `oasis_api`. Otherwise the access token is a
  userinfo-only token (type `at+jwt`) bound to the same WEB4 session; the bearer middleware refuses it everywhere else.
- Every token from `/oauth/token` names its client (`azp`) and scope. `/oauth/authorize` accepts only the avatar's own
  session token (no `azp`), so a client's token cannot authorise codes.
- The refresh token is sealed by the server (AES-256-GCM under a key derived from `SecretKey`): it works only for the
  client it was issued to, keeps the granted scope (a refresh may narrow it), and the WEB4 refresh credential inside is
  never in the client's hands.
- S256 PKCE is required for every client, confidential ones too (RFC 9700).
- Core (`work/oidc-hub-signing`): `IssueSessionAsync` and `RefreshToken` overloads take the client and scope, and the
  session token they mint carries `azp` and `scope`.
- Docs: SSO guide (PKCE for all, `AllowedScopes`, `invalid_scope`, token response, scope table with `oasis_api`), HerzID
  integration (the HERZ client needs `herzid`, and `oasis_api` only if it calls WEB4 for the avatar), DNA reference row.

Tests against the previous code (piece 1 plus the new `OidcScopeAndClientTests` only): 182 tests, 160 passed, 22 failed,
all 22 in `OidcScopeAndClientTests` (25 tests; the three that already pass are the two S256 cases where a confidential
client sends `plain` or no method, already refused for public clients, and the userinfo token ending with its session).
Green (unit test project, Release, OIDC filter): 183/183 passed (the 182 plus the new settings-check test for allowed
scopes). Whole unit test project: 2069 tests, 1902 passed, 165 skipped, 2 failed, neither in OIDC code:
`CqlVirtualProjectionTests.MixedComputedGroupingBindsExactReplacementAndAcceptsDistinctInputs` ("The query is too
complex to compile", the CQL compiler's budget while three builds shared the CPU) and
`AccountSurfacePolicyTests.GrpcRegisterStoresOnlyATypeTheCallerMayChoose(Wizard, "Wizard", Wizard)`. Both are re-run
alone in the piece 3 entry.

### 2026-12-21 - Piece 3: what the sign-in hub shows before the avatar approves

What changed:

- `GET /oauth/authorize/client?client_id=&redirect_uri=&scope=`: the checks of `/oauth/authorize` (registered client,
  exact redirect URI, allowed scope, the avatar's own session token) without issuing a code. Answer:
  `{ client_id, client_name, redirect_origin, scopes }` with `Cache-Control: no-store` and `Vary: Origin`; errors are JSON
  with the authorize codes (400 `unauthorized_client`, `invalid_request`, `invalid_scope`; 401 `login_required`); 404 with
  OIDC off. CORS for the hub origins only (the same named policy as authorize).
- Postman: the generator gives the OAuth requests their query, bearer, form body and a description; the collection is
  regenerated (878 requests).
- MCP: `api_surface_allowlist.json` names the route (it stays out of MCP and the route gateway); the WEB6 sign-in route
  guard test (`McpSignInTests`, WEB6 branch `work/oidc-hub-signing`) covers it.
- SDK (`@oasisomniverse/web4-api`, branch `work/oidc-hub-signing`): `oidc.authorizeClient`, regenerated from the controller
  with only the OIDC section of `endpoints.json` changed; the types generator keeps the read-header note. Smoke tests: 11/12
  before the regeneration, 12/12 after.
- Docs: SSO guide hub section; new `Docs/Devs/API Documentation/WEB4 OASIS API/OIDC-API.md`, linked from the WEB4 index.

Tests against the previous code (piece 2 plus the new `OidcAuthorizeClientTests`): 275 tests (OIDC classes,
`SandboxSessionRenewalTests`, `AccountSurfacePolicyTests`, `CqlVirtualProjectionTests`), 261 passed, 14 failed: 13 of the 14
`OidcAuthorizeClientTests` (the one that passes is the OIDC-off case, already a 404) and
`AccountSurfacePolicyTests.GrpcRegisterStoresOnlyATypeTheCallerMayChoose(Wizard, "Wizard", Wizard)`.

The two failures from the piece 2 full run, re-run alone: `CqlVirtualProjectionTests` passes 26/26, so its failure came
from the CQL compiler's budget under a loaded CPU. The `AccountSurfacePolicyTests` Wizard case fails every time, on the
Core commit this branch started from too: `AvatarManager.RefuseUnverifiedWizard` (Core `061daeb`, registration caller
checks) loads the calling Wizard from the store, and the test's mocked store has no such avatar. Not OIDC code; handed to
the coordinator for the owner of those checks.

Green (OIDC filter): 197/197 passed. The WEB6 guard test run is recorded in the piece 4 entry.

### 2026-12-21 - Piece 4: RS256 signing keys, ID tokens, the key set, the issuer only from configuration

What changed:

- `OASIS.Security.Oidc.SigningKeys` (`Kid`, `PrivateKeyPem`, `NotBefore`, `RetireAfter`; default `[]`, replaced not
  appended) in the C# class and all 24 DNA copies (22 here, 2 STAR ODK templates on its `work/oidc-hub-signing`), with
  DNA reference rows and the regenerated key index. DNA key sync: 24/24.
- The userinfo access token (type `at+jwt`) and the new ID token are RS256 with the `kid` of the newest key that may
  sign. `/oauth/jwks` publishes every key not yet retired, public parts only (`kty`, `use`, `alg`, `kid`, `n`, `e`),
  with `Cache-Control: public, max-age=3600`. Userinfo accepts only RS256 tokens of type `at+jwt` whose `kid` names a
  published key (RS256 pinned, no key search); `alg` none, HMAC with any key (the public key or the shared secret
  included), unknown kids and retired keys are refused.
- A code granted `openid` returns an `id_token` (`iss`, `sub`, `aud` and `azp`, `iat`, `exp`, `auth_time`, `nonce`);
  the refresh grant returns none. Discovery names RS256 and the claims.
- The issuer is `OASIS.Security.Oidc.Issuer` only (https, or http on a loopback host; no query or fragment), never the
  request's `Host` or `X-Forwarded-Host`. With OIDC enabled and no issuer, or no key that can sign, every OAuth endpoint
  answers 500 `server_error` naming the missing setting. Nothing is generated and the shared secret is never used
  instead. Keys under 2048 bits and PEMs without a private key are refused.
- `Scripts/Oidc/new_oidc_signing_key.py`: an RSA key (3072 bits by default) written to a new file outside every git
  repository with owner-only permissions; it prints only the kid (`oasis-YYYYMMDD-<thumbprint>`) and the DNA entry with
  `"PrivateKeyPem": "pending"`. Tests 5/5 (keys made in memory and in a temporary folder).
- `Scripts/Security/rotate_dna_secret.py`: list paths (`SigningKeys[0].PrivateKeyPem`) and `--value-file` for a
  multi-line value. Tests: 20 of 23 pass on the previous script (2 failures, 1 error), 23/23 after.
- Integration test (`ONODE/...WebAPI.IntegrationTests/Oidc/OidcEndToEndFlowTests.cs`): discovery, authorize with the
  avatar's own session, the code exchange, the ID token verified with the key set only, userinfo and refresh, over HTTP
  on a TestServer with the bearer middleware and a HyperDrive V2 local file store; the key is made in memory.
- Test harness (`ONODE/...WebAPI.TestHarness`): section 13 checks discovery and the key set, and with `OIDC_CLIENT_ID`
  and `OIDC_REDIRECT_URI` runs the whole flow and verifies the ID token by hand. A 404 is a warning, or a failure with
  `OIDC_REQUIRED=true`.
- ACTIONS-FOR-DAVID entry `OIDC-SIGNING-KEYS-2026-12-21`: the settings each deployment with OIDC on needs.
- Docs: SSO guide (ID token, key set, required settings, rotation), HerzID integration, DNA reference, WEB4 OIDC API
  page, Postman description; docs site `reference/oidc` page (OASISDocsWebsite `work/oidc-hub-signing`).

Tests against the previous code (piece 3 with the new settings class and the test hosts' key, and the new
`OidcSigningKeyTests` without the 5 tests that call the new key and issuer classes directly): 214 tests, 201 passed, 13
failed, all in `OidcSigningKeyTests`. The 5 of its 18 that already pass are refusals the old userinfo check made too
(unsigned, HS256, unknown key), the refresh grant without an ID token, and the trailing slash on the issuer. The
issuer test (`With_no_issuer_configured_discovery_never_names_the_host_the_request_claims`) fails on the previous code,
which named `other.example`.

WEB6 sign-in route guard (`McpSignInTests`, piece 3): 20/20.

After the change: OIDC unit tests 229/229. Integration (`FullyQualifiedName~Oidc`) 1/1: the first run stopped at authorize
because the test host had no CORS step for the hub policy that authorize names (piece 1); the host now runs routing, CORS
and the bearer check in the production order and the test checks that the hub origin may read the authorize answer. The
integration and harness projects build in Release. Full ONODE WebAPI unit test project: 2115 tests, 1949 passed, 165
skipped, 1 failed: `AccountSurfacePolicyTests.GrpcRegisterStoresOnlyATypeTheCallerMayChoose(Wizard, "Wizard", Wizard)`, the
same failure as on the base (piece 3 entry), handed to the coordinator. Script tests: `test_rotate_dna_secret` 23/23,
`test_new_oidc_signing_key` 5/5. DNA key sync 24/24; Postman regenerated (878 requests).

### 2026-12-22 - Piece 5 (part): the SDK token call

- `oidc.token` sent JSON to `POST /oauth/token`, which takes only a form, so it always failed. The SDK extractor now marks
  an action with `[Consumes("application/x-www-form-urlencoded")]` as `bodyEncoding: "form"`; the generated call sends
  the fields as a form, and the HTTP client sends a `URLSearchParams` body as a form. The OIDC section of `endpoints.json`
  is regenerated with its query parameters, request type and summaries, keeping the method names.
- The types generator skipped every method with a body parameter (`chat.sendMessage`, `eggs.discoverEgg` and others were
  missing from the `.d.ts` files); it now reads every call form.
- SDK tests: 12/15 on the previous source (the 3 new tests fail), full `npm test` 32 passed, 0 failed, 1 skipped after.
  The skipped coverage test, run with `OASIS_CONTROLLERS_DIR` set to this branch's controllers: the OIDC routes match;
  it fails on 8 missing and 5 stale routes in other areas (see open items).
- SDK commit `147dd20c6b` on `work/oidc-hub-signing`.

### 2026-12-22 - Piece 5 closed (Sonnet session)

- Docs site: `reference/oidc.html` (OASISDocsWebsite worktree `oidc-signing`, commit `4d930fc`) already documents the discovery document, `GET /oauth/jwks` (key fields, one-hour cache, rotation with two keys listed) and the RS256 ID token (claims `iss`, `aud`, `exp`, `nonce`, `sub`, `azp`, `iat`, `auth_time`, verification steps). Checked against the controller: nothing missing.
- `Scripts/check_api_surface_sync.py` run with the SDK worktree's `src/modules` as the WEB4 SDK root: every OIDC route has an SDK method, MCP tool, Postman request, gRPC rpc and GraphQL field. WEB4 SDK 869/877; the 8 routes without an SDK method are the Keys private WIF routes, the messaging group invitation routes and the NFT file import/export routes, owned by those areas (their SDK branches add them). Other SDKs were not checked out in this run (reported as skipped, not as passing).
