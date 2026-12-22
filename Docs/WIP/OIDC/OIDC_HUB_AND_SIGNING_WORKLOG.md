# OIDC sign-in hub, scopes and token signing: work log

Branch `work/oidc-hub-signing` (OASIS, and the same branch name in the STAR ODK, Core and WEB6 submodules and in the
WEB4 npm SDK and docs-site worktrees). Built by the OIDC builder (Claude). Local only: nothing is pushed.

## Progress

| # | Piece of work | State |
|---|---|---|
| 1 | Hub-only CORS chosen by endpoint, JSON mode only for the hub, DNA list handling, `HubOrigins` empty by default, docs | done |
| 2 | Scopes per client, tokens marked with their client, first-party tokens only at authorize, refresh bound to client and scope, S256 PKCE for every client | done |
| 3 | `GET /oauth/authorize/client` (what the hub shows before the avatar approves) | open |
| 4 | RS256 signing keys, ID token, JWKS, discovery | open |
| 5 | API surfaces: SDK, Postman, MCP list, docs site, harness and end-to-end test | open |

Done: 2/5.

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
