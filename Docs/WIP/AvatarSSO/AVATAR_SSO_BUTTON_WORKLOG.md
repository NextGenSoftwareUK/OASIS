# Sign In With OASIS Avatar: design, plan and work log

Owner: Sign-in session (Claude). Branch: `work/avatar-sso-button`. Code: `Tools/AvatarSSO` (core, brand, tests).

## Findings (21 Dec 2026)

- The 7 existing Avatar SSO SDKs (`STAR ODK/.../ClientApp/public/downloads/oasis-avatar-sso-sdk-{angular,nextjs,pack,react,svelte,vanilla,vue}`) are stubs: they redirect to an `/authorize` URL read from a build-time env var and call `/avatar/session`, endpoints that do not exist. 6 more full WebUI devkits (`oasis-webui-devkit-*`) and the API SDKs (`oasis-web4-*`, `OASIS-API-Javascript-Package-WEB4..10`, UI component libraries per framework) exist beside them.
- WEB4 `OidcController` on `integration/audit3-fixes` is the fixed flow: registered clients (`OASIS.Security.Oidc.Clients`), exact redirect URIs, PKCE S256 mandatory for public clients, single-use codes, empty JWKS (HS256 never leaves the server; clients read claims from `/oauth/userinfo`). Routes are at the root: `/oauth/authorize`, `/oauth/token`, `/oauth/userinfo`. The original (L-5) flow must not be used.
- Gap: `/oauth/authorize` identifies the avatar only by a bearer header, which a browser redirect cannot send, and OASIS has no sign-in page.

## Design

1. Button (`<oasis-signin-button>`, framework wrappers over it): variants light, dark, outline; sizes small, medium, large, icon; text forms "Sign in / Sign up / Continue with OASIS Avatar" plus `text-only`; 44 px touch target, focus ring, busy spinner with "Opening OASIS sign-in..." and disabled while busy. Brand assets live only in `Tools/AvatarSSO/brand` (mark + three button SVGs); everything else imports from there.
2. Flow: site calls `signIn()` -> browser goes to the **OASIS sign-in hub** (one page on the OPORTAL origin, `https://oasisomniverse.one/sso`) -> hub signs the avatar in (or offers sign-up), holds the OASIS login on its own origin so every other OASIS site is one click (that is the SSO) -> hub calls `/oauth/authorize` with the avatar bearer and redirects to the site with `code` + `state` -> site's callback page calls `handleCallback()` (state check, `/oauth/token` with the PKCE verifier, `/oauth/userinfo`).
3. Each site registers one public client (client id + exact redirect URIs) in DNA `Oidc.Clients` (all DNA copies and Railway `OASIS_DNA_JSON` must change together).

## Needed from the audit session (asked 21 Dec)

`/oauth/authorize` to answer `Accept: application/json` with `{ redirect_url }` (same client, redirect and PKCE checks; CORS limited to the registered origins) so the hub can call it with fetch. Until agreed, the hub is blocked; nothing else in OIDC is touched.

## Our World (Unity) recommendation

Use the device / system-browser flow, not the web component: Unity opens the system browser (or a custom-tab) to the same hub with `code_challenge`, and receives the code on a loopback `http://127.0.0.1:<port>/cb` or custom scheme (`ourworld://cb`) redirect registered for the Our World client; the game exchanges the code with the PKCE verifier. For consoles/TV use the device-code variant (hub shows a short code, game polls). A tiny C# `OasisAvatarSso` class in the Unity SDK (`oasis-web4-unity-sdk`) mirrors `signIn`/`handleCallback`. Needs: loopback and custom-scheme redirect URIs allowed for native clients in the registry (exact match, port range rule decided with audit).

## Progress (done/total)

| Item | Done/Total |
|---|---|
| Brand assets (mark, light, dark, outline) | 4/4 |
| Core flow + web component + types + unit tests (8 pass) | 1/1 |
| Framework SSO SDKs (angular, nextjs, react, svelte, vanilla, vue, pack) | 0/7 |
| Full framework SDKs / devkits (angular, nextjs, react, svelte, vanilla, vue) | 0/6 |
| Sites live with Playwright e2e (OPORTAL, Founders, Trust) | 0/3 |
| Sign-in hub page | 0/1 (blocked on authorize JSON answer) |
| Our World plan written | 1/1 |
| Integration test, harness | 0/2 |

## Work log

- 21 Dec 2026: surveyed SDKs and OIDC; built `Tools/AvatarSSO` core (PKCE client, button element, brand SVGs, d.ts, node tests, 8/8 pass); wrote this plan; messaged the audit session about the authorize JSON answer. Open: wrappers, hub, site rollout, Playwright, integration test and harness, docs site pages, Postman/MCP unaffected until an endpoint changes.

## Scope additions from the Tech Lead (21 Dec 2026)

1. Docs: OASISDocsWebsite (guide per framework, button and SDK reference), OASISLearnWebsite tutorial (site, then Unity device/browser flow), API docs + Postman for any OIDC change; on Development and master.
2. Signing: RS256 with public keys at the JWKS endpoint, rotation by `kid`, private key only in the DNA secret path. The audit-3 integration signs HS256 with an empty JWKS, so this is a Core change that goes to the audit session for review. Status: asked the audit session who owns it (21 Dec). Our packages assume token endpoint + userinfo only until RS256 lands.
3. Reverse direction ("Continue with Google, Facebook, Apple, GitHub, Microsoft, X ..."): one generic external-provider layer (OIDC where supported, OAuth2 + profile call otherwise), config-driven in the DNA per provider (enabled, client id, secret; typed defaults, every copy). Tier 1 first: Google, Apple, Microsoft, Facebook, X, GitHub; then LinkedIn, Discord, Amazon, Twitch, Reddit, Spotify, Slack, Yahoo; gaming (Steam OpenID 2.0, Epic, Xbox, PlayStation); wallets (SIWE EIP-4361, Sign-In With Solana via KeyManager/WalletManager); regional (WeChat, LINE, Kakao, Naver, VK, Telegram, TikTok). Rules: validate ID tokens server side against published keys; link to an existing avatar only with a verified email and the user's confirmation, never a silent merge; storage is one link holon per linked account parented to the avatar (provider, subject, verified email, link date) with a unique claim on (provider, subject), sign-in resolves by that key; avatar metadata is display-only. Developer-app registrations go in ACTIONS-FOR-DAVID grouped by provider. Not started: needs a design pass first (check Core/ONODE for existing external-login code).

## Progress (done/total), added

| Item | Done/Total |
|---|---|
| OIDC authorize JSON mode + hub-only CORS (commit 9f82bcc01f, branch work/avatar-sso-authorize-json, 9 tests pass, awaiting Opus review) | 1/1 |
| RS256 + JWKS rotation | 0/1 |
| External-provider layer + tier 1 providers | 0/6 |
| Docs sites (Docs, Learn), Postman | 0/3 |

- 21 Dec 2026 (design change, David via Tech Lead): linked external accounts are stored in the avatar's metadata, not as link holons. Uniqueness is a Core unique claim on "<provider>:<subject>" owned by the avatar, taken atomically when the account is linked and released when unlinked. Sign-in resolves the claim to the avatar directly. A link is never made unless the claim succeeds. Verified email, user confirmation and no silent merges still apply. This replaces the link-holon storage in the scope-additions section above.

- 21 Dec 2026 (refinement, AGENTS.md "Keep the holon count lean"): the claim on "<provider>:<subject>" is temporary, never a permanent holon. Link flow: take the claim (with an expiry in case of a crash), query avatars by that metadata key and refuse if one already owns it (the claim stops two requests both passing the check), save the avatar metadata, then remove the claim whether the save succeeded or failed. After the save, ownership lives only in avatar metadata; sign-in resolves by the metadata key (indexed lookup where the provider supports one). Replaces the permanent claim in the entry above.

- 21 Dec 2026 (audit-3 review of 9f82bcc01f, fixes + RS256 on `work/oidc-hub-signing`, audit session builds them; I leave OidcController, Startup CORS and the Oidc DNA keys alone until it sends SHAs). What this means for the hub and the packages:
  1. JSON mode only when `Origin` is exactly a `HubOrigins` entry and `Accept` prefers application/json; everyone else gets the 302. `HubOrigins` default becomes empty, so the real hub origin must be set in the DNA when the hub ships (a dedicated sign-in origin is preferred over the apex site).
  2. Scope is bound to the code; a client gets a userinfo-only token unless registered for a full-access scope. PKCE S256 is required for every client (the core client already sends it). A token issued to a client cannot call authorize.
  3. New client-details endpoint for the consent screen (`{client_name, redirect_origin, scopes}`): the hub must show it and require a click before calling authorize.
  4. `/oauth/token` returns an RS256 `id_token` when `openid` is granted; JWKS publishes the keys. The core client will verify it (RS256 pinned, kid from JWKS) once the SHA is pinned.
  5. The WEB4 SDK stops sending Content-Type and Idempotency-Key on GET, so the hub can use it.
  Next on my side once SHAs arrive: hub page (consent, no framing, no token in URL), id_token verification in the core, wrappers.

## Status 22 Dec 2026 (supersedes the progress tables above)

| Item | Done/Total | Where |
|---|---|---|
| Brand assets (mark, light, dark, outline) | 4/4 | `Tools/AvatarSSO/brand` |
| Core flow (PKCE, state, nonce, RS256 id_token verify), button element, types, unit tests | 21/21 tests pass | `Tools/AvatarSSO` |
| Framework wrappers (react, vue, svelte, angular, nextjs, vanilla) | 6/6 | `Tools/AvatarSSO/frameworks` |
| Avatar SSO SDK packs and WebUI devkits carrying the button | 13/13 | STAR-ODK branch `work/avatar-sso-button`, `Scripts/AvatarSso/sync-sdk-packs.js` |
| Sign-in hub page (consent, busy states, no token in URL) with e2e on 3 engines x 3 sizes | 54/54 e2e, 7 unit | OPORTAL-JS `work/avatar-sso-hub`, `sso/` |
| Site: Trust (button on login and register, callback, e2e) | 54/54 e2e | trust `work/avatar-sso-button` |
| Site: Founders (button in nav, callback, e2e) | 27/27 e2e | NFTFoundersLandingPage `work/avatar-sso-button` |
| Site: OPORTAL (is the hub; own sign-in stays native) | 1/1 | as the hub row |
| Docs site page + nav in every page | 1 page, 26 pages linked | OASISDocsWebsite `work/avatar-sso-docs` |
| Learn module 19 (site, then Unity) | 1/1 | OASISLearnWebsite `work/avatar-sso-learn` |
| Our World (Unity) plan | 1/1 | above and Learn module 19 |
| OIDC server side (JSON authorize, hub CORS, RS256, client details) | built by the audit session | OASIS `work/oidc-hub-signing` (not duplicated here) |
| External providers (Google, Apple, ...) | design only, 0/6 tier 1 | `EXTERNAL_PROVIDERS_DESIGN.md` |
| ACTIONS-FOR-DAVID entry | 1/1 | `SIGN-IN-WITH-OASIS-2026-12-22` |

Found and fixed on the way: the button passed `undefined` options over the defaults (hub URL became "undefined"); Trust/Founders static test servers did not serve directory indexes; the hub's `main` overflowed on phones.

Open: (1) external-provider layer: build with the audit session's Opus review, decide the claim primitive in Core; (2) the e2e on the sites run against a mocked hub: a run against the real dev hub needs the clients registered (ACTIONS-FOR-DAVID) and the OIDC branch deployed; (3) Postman, MCP and the npm SDKs: no endpoint was added by this work (the audit's OIDC branch owns those); (4) the npm full SDKs (`@oasisomniverse/web4-api` ...) do not yet re-export the button: they are API clients, the framework devkits carry it; (5) docs on master/main: the docs-site and learn repos have only `main`; this branch must be merged to Development and master of OASIS for the Tools and Docs files.

## 22 Dec 2026, evening: external provider layer built (tier 1)

| Item | Done/Total | Where |
|---|---|---|
| Providers: Google, Apple, Microsoft, Facebook, X, GitHub (OIDC adapter 3, OAuth2+profile adapter 3) | 6/6 | OASIS `work/ext-providers`, `Services/ExternalAuth`, `Controllers/ExternalAuthController.cs` |
| Core: link/find/unlink in avatar metadata, temporary expiring claim holon (create-if-absent by deterministic id, expiry takeover, released after save), external session | 1/1 | Core `work/external-accounts` (`AvatarManager-ExternalAccounts.cs`) |
| DNA typed class + every JSON copy (22 of 24; the 2 without a Security/Oidc block are the system and override files) | 22/22 | OASIS `work/ext-providers`; STAR ODK templates and Railway still to do (ACTIONS-FOR-DAVID) |
| Unit tests (id token incl. alg none/RS256 only/kid refetch, policy, client, store) | 37/37 | ONODE.WebAPI.UnitTests |
| Core unit tests (claim ids, key names) | 11/11 | Core.UnitTests |
| Integration tests (real HTTP against a loopback OIDC provider) | 5/5 | ONODE.WebAPI.IntegrationTests |
| Harness (`dotnet run -- external-auth`) | 1/1 | ONODE.WebAPI.TestHarness |
| Surfaces: REST, gRPC, GraphQL (generated), Postman, MCP route catalogue, npm `externalAuth` module, docs (API reference, DNA reference, docs site, Learn step 6, browser client in the 13 packs) | 7/7 | see branches |
| Real-provider acceptance (test-mode apps) | 0/6 | waiting on David's developer apps |
| Provider-less UI buttons on OPORTAL login page + Playwright | 0/1 | not started: OPORTAL login is a separate UI piece |

Review for the audit session (Opus): `ExternalIdTokenValidator` (RS256 pin, kid refetch, azp), `AppleClientSecret` (ES256 signing), the policy ordering in `ExternalSignInPolicy`, and the claim primitive in Core. The metadata lookup uses `HolonManager.LoadHolonsByMetaDataAsync(..., HolonType.Avatar)`: confirm each provider indexes avatar metadata (an unindexed provider scans). Development was broken at origin/Development (Mongo/SQLite providers still referenced the removed name-claim interface); building needed Warp's `work/warp-remove-claims` merged in, which is merged into `work/ext-providers`.

## 22 December 2026 (Sonnet 5.5): Opus security review fixes (External-Auth-Review-2026-12-22, 0 Critical, 2 High, 5 Medium, 6 Low)

Done 13/13 findings; branches work/external-accounts (Core 216e0a9), work/ext-providers (rebased onto Development, own commits only, no copy of the name-claim removal), work/avatar-sso-button (client and STAR packs).
- H1: claim holon is now a create-only conditional write (HolonManager.TakeExpiringClaimAsync); concurrency tests prove one winner.
- H2: flow bound to the starting browser by an HttpOnly SameSite=None cookie (hash on flow and ticket); callback and redeem refuse another browser; link redeem needs the starting avatar. Resolution moved to redeem time.
- M1 ticket in the URL fragment plus no-referrer; M2 no avatar from an unverified email; M3 email lookup fails closed; M4 owner token, revision-checked takeover and release, 120 s; M5 recent sign-in (JWT iat now set) plus notice email plus already-linked guard.
- L1 Apple iat, cached secret, P-256 check; L2 passwordUnset flag; L3 xms_edov documented; L4 JWKS fetch gate and failure throttle; L5 PublicBaseUrl required; L6 flow cap (429) beside the per-IP limiter.
- Open: PR 672 (Warp) not merged, so Development itself does not build (Mongo and SQLite still use the removed name-store interface). The rebased branch was verified only on the earlier tree that included that merge. Re-run WebAPI.UnitTests, Core.UnitTests and CI once 672 lands. Railway pins follow the Core gitlink. Real-provider runs still need David's app registrations.

## 22 December 2026 (Sonnet 5.5): fixes for the Opus fix verification (N1-N7, M5, L6)

- N2 (the big one): the binding cookie is gone. The page keeps a random verifier in sessionStorage, sends SHA-256 of it at start, and sends the verifier at redeem; the ticket only redeems in that tab. Login CSRF is still closed because a ticket landing in another browser has no verifier, and the attacker never sees the ticket (it is in the victim's fragment). Works with third-party cookies blocked. Proven in Chromium, Firefox and WebKit with a cross-site mock API (Tools/AvatarSSO/tests/e2e, 3/3 PASS, no cookie seen). Cookie items N3, N6 and the Secure nit and the CORS-credentials nit disappear with it (the credentialed CORS change is reverted).
- N1: JWT auth_time (set at a real sign-in, copied on refresh via RefreshToken.AuthTime); the link rule checks it, refuses a token without it.
- N4: second claim on avatar+provider serialises concurrent links. N5/L6: 20 open flows per client address (right-most X-Forwarded-For) plus the global 10,000 cap. N7: a sign-up that loses the link race deletes the avatar it created. Nit: a claim with no readable expiry is replaceable.
- M5 second factor: auth_time moves only when a session is issued, which for a 2FA avatar is after the second factor; no separate step-up prompt was added.
- Tests: WebAPI external 56/56, Core 5884 passed, SDK client 29/29 plus the 3-browser e2e, SDK module test added.

## 22 December 2026 (Sonnet 5.5): re-check leftovers (N4, N5, M5)

- M5: an avatar with MFA on must give a fresh authenticator or recovery code to link a provider (MfaService.ConfirmFreshAsync, body fields secondFactorCode/recoveryCode; 403 second_factor_required or second_factor_invalid, and the ticket is not used up). The browser helper keeps the ticket and verifier and retries with the code.
- N5: the flow cap now keys on the connection address (set by the forwarded-headers middleware from OASIS.Security.TrustedProxyNetworks only; the header is never parsed here), IPv6 grouped by /64. The refresh-token IP no longer records the raw header. The trusted-proxy DNA list itself is on fix/pipeline-and-realtime and not yet on Development; until it lands the middleware's current options decide who is trusted.
- N4: NOT revision-checked: HolonManager.UpdateSystemRecordAsync exists only on unmerged branches (fix/billing-and-orders and others), not Development, and AvatarManager has no revision-checked avatar save. Instead one claim per avatar (any provider) serialises concurrent links, so two links at once get CLAIM_BUSY rather than overwriting each other; a link racing a non-link avatar save is still unguarded. Switch to the revision-checked write when it lands on Development.
- Nit: a failed orphan-avatar delete is logged. Tests: WebAPI external+MFA 79/79, Core 18/18 filtered, client 30/30.
