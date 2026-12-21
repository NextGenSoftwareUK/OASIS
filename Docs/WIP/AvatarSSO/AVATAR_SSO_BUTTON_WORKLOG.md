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
