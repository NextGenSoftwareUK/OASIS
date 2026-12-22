# Pipeline and realtime fixes - work log

Branch `fix/pipeline-and-realtime` (parent repo and the Core, WEB6 and STAR ODK submodules). Owner: B22b (Claude).

## Progress

Items done: 1/8 (code committed; tests red on the old code, green run pending the combined build).

| # | Item | Status |
|---|---|---|
| 1 | Forwarded headers trusted only from proxy networks in the DNA; one shared helper for WEB4-WEB10 and STAR; no X-Forwarded-Host; WEB6 URL for CQL ask from DNA/env | committed |
| 2 | One client address helper; raw X-Forwarded-For readers removed | open |
| 3 | Calling app resolved once from id and key; sealing, purge, access log and purge audit read only that | open |
| 4 | Messaging realtime: presence and typing limited to shared conversations, sockets end with their session, ticket and socket caps | open |
| 5 | Map visits score once per avatar, location and season; daily board cap; purpose limit; location by id | open |
| 6 | Social provider token only in the body and never returned | open |
| 7 | Map catalogue rows are system records; a bad row is skipped and reported | open |
| 8 | Map history and stats only for the manager's own avatar | open |

## Railway / DNA values for David

| Key in `OASIS_DNA_JSON` | Value | Where |
|---|---|---|
| `OASIS.Security.TrustedProxyNetworks` | default `["10.0.0.0/8","172.16.0.0/12","192.168.0.0/16","100.64.0.0/10","fc00::/7","127.0.0.0/8","::1/128"]`; no change needed, narrow after confirming the edge range | every service (WEB4-WEB10, STAR) |
| `OASIS.Web6.Web6BaseUrl` | dev: `https://dev.api.web6.oasisomniverse.one`; staging: the staging WEB6 URL; live: default `https://api.web6.oasisomniverse.one` (unless `OASIS_WEB6_BASE_URL` is set) | WEB4 |

## Entries

### 21 December 2026 - item 1, forwarded headers

- New Core helper `Services/Hosting/TrustedProxyForwarding.cs` (`UseOASISForwardedHeaders`, `CreateOptions`, `ClientAddress.Of`). It trusts `X-Forwarded-For` (right-most entry only) and `X-Forwarded-Proto` only from `OASIS.Security.TrustedProxyNetworks`; `X-Forwarded-Host` is never honoured; an invalid CIDR stops start-up.
- Wired with one line in WEB4 `Startup.cs`, WEB6, WEB7, WEB8, WEB9, WEB10 and STAR WebAPI `Program.cs`. The old WEB4 options method, the WEB6 options block and the STAR `Configure<ForwardedHeadersOptions>` block are gone.
- `CqlTextMiddleware.Web6BaseUrl` now takes the DNA (`OASIS.Web6.Web6BaseUrl`) or `OASIS_WEB6_BASE_URL`, never the request host.
- DNA: two new keys in `OASISDNA.cs` with typed defaults, added to all 24 JSON copies (Default, Development, the native and ONODE harnesses, 18 provider harness copies and the two STAR ODK templates); key index regenerated; per-key docs in `Docs/Devs/OASIS_DNA_Reference.md`. `OASIS_DNA_SYSTEM.json` is encrypted and was not changed (needs its key).
- ACTIONS-FOR-DAVID entry PIPELINE-TRUSTED-PROXIES-2026-12-21: confirm the Railway edge address range from a request log.
- Tests (WAPI unit tests): `ForwardedHeadersTrustTests`, `ForwardedHeadersHostWiringTests` (7 hosts). Red on the old code: 12 of 12 failed (public caller took the forwarded address, X-Forwarded-Host changed the host, the WEB6 address followed the host, no host used the shared helper).
