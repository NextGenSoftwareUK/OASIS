# Password reset flow work log

Branch `fix/reset-flow` (parent, API Core, WEB6 and STAR ODK). Follow-up batch B19c on the reset flow and the shared API key
gate. Each item is a root-cause fix with a test shown failing on the old code first.

## Progress

5/16 items done.

| Item | Status |
|---|---|
| API key gate: one health path per host, matching its deploy health checks; WEB4 keyless routes; deploy-config guard test; WEB5 to WEB10 Docker HEALTHCHECKs | done |
| Gate: WebSocket paths keyless only for a real upgrade (WEB4 `/ws/onode`, `/ws/messaging`); WEB6 `/v1/ws/session` needs the key | done |
| Gate: keys compared as fixed-size digests, so the key length does not show | done |
| Gate: pipeline tests on every host (WEB4, STAR, WEB6 to WEB10) | done |
| Gate: WEB6 `/mcp` needs the key; the OASIS MCP server sends it | done |
| Docs: RequireApiKey description; OASISWebSiteURL default | 1/2 (RequireApiKey done) |
| Tests that change process environment in non-parallel collections | 2/3 (WEB6, STAR done; ONODE not) |
| No email address in the logs of the email lookups | not done |
| Ordinary saves never write the reset fields; reserved metadata keys refused on every write path; retired issue-time key removed | not done |
| Per-source fairness for pending reset work, with a dropped-request counter | not done |
| Drain pending reset work on host shutdown; STAR CLI wait with a timeout | not done |
| Issue, validate and reset use one provider resolution (HyperDrive V2) | not done |
| STAR DNA templates' default reset link | not done |
| Reset return URL: `//` path rule | not done |

## 2026-12-22

- API key gate (`OASIS Architecture/HostMiddleware/ApiKeyMiddleware.cs`): every host now names its own `ApiKeyGatePaths`:
  a health path (the path its deploy health checks probe), its keyless routes and its WebSocket paths. `/health` and `/ws`
  are no longer keyless on every host.
  - WEB4: `/api/health`; Stripe webhooks (subscription and OLAND), OLAND checkout return and NFT metadata, OpenID Connect
    discovery, jwks, authorize, token and userinfo; `/ws/onode` and `/ws/messaging` for an upgrade only.
  - STAR `/api/health`, WEB6 `/v1/health`, WEB7 to WEB10 `/health`. WEB6 `/mcp` is no longer keyless.
  - A WebSocket upgrade is read from the request headers (GET with Connection: upgrade and Upgrade: websocket, or an
    HTTP/2 extended CONNECT), because on WEB6 the gate runs before UseWebSockets.
  - Keys are compared as SHA-256 digests in constant time.
- Docker HEALTHCHECKs of WEB5 to WEB10 used curl, which the aspnet images do not have, and WEB6 to WEB10 probed
  `/api/health`, which they do not serve. They now use node (copied into each image) like WEB4, on the real health path.
  Railway does not run the Docker HEALTHCHECK; the release gate probes Swagger.
- OASIS MCP server: sends `X-OASIS-API-Key` from `OASIS_API_KEY` on every request; README and npm README updated.
- Tests: `ApiKeyGateHostTests` (shared, linked into each host's integration tests) with `DeployHealthChecks`, which reads
  railway.json/toml, every Dockerfile HEALTHCHECK and docker-compose and maps each to its host. New integration test
  projects for WEB7 to WEB10 and a unit test project for the MCP server, all in the solution.
  - Red on the old code: WEB4 3/6 failed, WEB6 2/5, STAR 2/4, WEB7 1/4, WEB8 1/4, WEB9 1/4; WEB10 4/4 failed at start
    (see the WEB10 note in the results below); MCP server and ONODE unit tests did not compile (new API).
  - Results on the new code: see below.
- Docs: `Docs/Devs/OASIS_DNA_Reference.md` RequireApiKey row rewritten to match. Coverage inventory updated.
- Unfinished work for the other items was taken out of the worktree, so the branch builds.

### Results on the new code (22 December 2026, Sonnet session)

- Host gate tests, run from the committed tree: WEB4 7/7, WEB6 5/5, WEB7 4/4, WEB8 4/4, WEB9 4/4, WEB10 4/4, STAR 4/4. MCP server unit tests 9/9. ONODE WebAPI unit tests for the gate 70/70.
- WEB10 first failed 4/4 at start: its test-output `OASIS_DNA.json` was a file of NUL bytes (damage from the reboot), so the host booted with no DNA. Deleting it and rebuilding copied a good one; no code change.
- Not done here (still open from the review): FB-RST-23 to FB-RST-27 and FB-RST-28 to FB-RST-34 except the parts above (health paths FB-RST-22, `/ws` upgrade-only FB-RST-30, key digest FB-RST-31, per-host tests FB-RST-32, `/mcp` FB-RST-33).

### FB-RST-23 to FB-RST-34 and the earlier builder's follow-ups (22 December 2026, Sonnet 5.5 builder)

- **FB-RST-23:** the per-provider and "all providers failed" email lookups no longer put the address in any log text (Core `AvatarManager-LoadForProvider.cs`, `-Load.Avatar.cs`). The test log capture now also reads warnings.
- **FB-RST-24:** one pending job per address, a 2-minute hold on each place, a dropped-request counter, and a per-client limit of 5 a minute on the WEB4 REST route (HTTP 429). The GraphQL and gRPC routes rely on the global limiter and the per-address and 32-place limits.
- **FB-RST-25:** every host (WEB4, WEB6, WEB7 to WEB10, STAR) waits up to 20 seconds on shutdown for reset work in progress (`HostMiddleware/PasswordResetShutdown.cs`, linked into each host); the STAR CLI wait gives up after 60 seconds with a message.
- **FB-RST-26:** the provider pin applies in Legacy mode only; V2 issues and redeems through the same routing. Not run on a live V2 setup.
- **FB-RST-27:** every save of an existing avatar now gets the stored reset fields back (a save that carries none no longer clears a pending reset). If the stored copy cannot be read, a save that carries no reset fields goes ahead; one that carries them is refused as before.
- **FB-RST-28:** the two STAR DNA templates and three test-harness DNA copies now use `https://oportal.oasisomniverse.one`; `Scripts/check_dna_key_sync.py` now fails when any copy's reset page host differs from the Default DNA's, and when the DNA reference's documented default drifts.
- **FB-RST-29:** a return address with an empty path segment is refused (host-only entries too).
- **FB-RST-30, 31, 32, 33:** already done by the gate work above (upgrade-only sockets, digest compare, gate tests on every host, `/mcp` needs the key). The WEB6 session socket stays behind the key: its handshake needs an Authorization header, which a browser cannot send either.
- **FB-RST-34:** DNA reference default corrected; the exact-path sentence added to the OASISDocsWebsite and OASISLearnWebsite password-reset branches.
- **Follow-ups:** the reserved session cutoff metadata key is kept at its stored value on every save except the server's own revocation and reset writes; the unused `oasis_password_reset_issued_utc` key is removed on the next reset save; `RestTransportStartupTests` runs in its own non-parallel collection.
- Tests: Core 637/637 in the avatar, password-reset and session filters; full Core.UnitTests 6088 passed before the cutoff change (5 skipped, not from this work).


## 22 December 2026 - Sonnet 5.5 (Claude): email change and password change for a signed-in avatar (M4)

- Added `AvatarManager.RequestEmailChangeAsync`, `ConfirmEmailChangeAsync` and `ChangePasswordAsync` (Core, new file `AvatarManager-EmailChange.cs`).
- Email change: needs the current password; the new address is stored on the avatar with only the hash of a one-time code (1 hour); it is applied only when the code mailed to the NEW address is confirmed (single use, checked again for a taken address). The request reply is the same whether or not the address is in use.
- Password change: needs the current password and a sign-in no older than 10 minutes (the `auth_time` claim; same claim name as OASIS PR 711). Every refresh token except the caller's own cookie token is revoked.
- Routes: POST `/api/avatar/change-email`, `/confirm-email-change`, `/change-password` (signed-in, rate limited). gRPC, GraphQL and the Postman collection regenerated from them.
- Tests: `AvatarEmailAndPasswordChangeTests` 7/7, with the password reset tests 213/213.
- Open: until PR 711 lands, tokens carry no `auth_time`, so change-password answers RECENT_SIGN_IN_REQUIRED (sign in again does not help until 711 adds the claim). npm SDK, MCP package and OASISDocsWebsite pages are in other repositories and are not updated here. Dropping `Password` from the REST update routes is still open.
