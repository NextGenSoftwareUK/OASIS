# OIDC sign-in hub, scopes and token signing: work log

Branch `work/oidc-hub-signing` (OASIS, and the same branch name in the STAR ODK, Core and WEB6 submodules and in the
WEB4 npm SDK and docs-site worktrees). Built by the OIDC builder (Claude). Local only: nothing is pushed.

## Progress

| # | Piece of work | State |
|---|---|---|
| 1 | Hub-only CORS chosen by endpoint, JSON mode only for the hub, DNA list handling, `HubOrigins` empty by default, docs | done |
| 2 | Scopes per client, tokens marked with their client, first-party tokens only at authorize, refresh bound to client and scope, S256 PKCE for every client | in progress |
| 3 | `GET /oauth/authorize/client` (what the hub shows before the avatar approves) | open |
| 4 | RS256 signing keys, ID token, JWKS, discovery | open |
| 5 | API surfaces: SDK, Postman, MCP list, docs site, harness and end-to-end test | open |

Done: 1/5.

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
counts are recorded in the next entry.

Still open: pieces 2 to 5.
