Superseded by [SESSION_RENEWAL_STATUS.md](../SESSION_RENEWAL_STATUS.md). Historical rollout commands are completed; do not replay.

# WEB4 demo session renewal

Updated 1 November 2026. Local implementation verified; API4434e2c28 deployment6402f4ec-b203-42a5-8508-589f683708fc SUCCESS. Live protocol failed securely at initial cookie validation; frontend publication pending. Provider/browser counts remain35hosted HTTP/5browser/30open.

## Root causes and correction

- Sandbox session authentication omitted its generated refresh cookie. Normal and demo authentication now share AvatarSessionCookie; missing access/refresh credentials cannot publish a successful demo session.
- Wildcard CORS cannot support cookie credentials. Exact https://web4.oasisomniverse.one receives explicit-origin credentialed CORS; other clients retain existing public bearer CORS. Both expose operation IDs and responses vary by Origin.
- Browser auth now sends cookie credentials and serializes login, refresh and logout. Expiry preflight happens before the original request. Uncertain rotation is blocked rather than retried; no automatic fresh avatar or replayed write.
- JWT remains memory-only. Stable avatar/environment/generation identity survives renewal; old identity/environment responses cannot publish into a new session. CQL discovery/results/preparation and HyperDrive/ORM calls share these guards.
- Logout revokes the normal refresh credential and clears its scoped cookie. Genuine failures are reported; no request retry.
- HTTP acceptance harness stores access + encoded cookie header together in one DPAPI bundle, versioned in its existing ACK. Rotation journals intent/response, requires same owner, and atomically replaces one credential bundle. Pending rotations stop further actions. Retained legacy JWT-only cohorts are never silently replaced.

## Local verification

- API16/16:15cookie/session/proxy/preflight checks plus1shipping GraphQL schema check; zero skips.
- Client80/80:12session-state/rotation/logout/context cases, CQL renewal integration and existing affected preparation/UI regressions; zero skips. This is in-memory client testing, not browser certification.
- Credential tool9/9: encoded-cookie retention, same owner, one atomic bundle install, missing/unknown outcomes and no replay. Tiny owned test fixture directory removed at teardown.
- Initial compile had test type aliases wrong (fixed without changing production contracts). Initial UI tests assumed synchronous fetch; replaced assumptions with request-start gates. One stalled owned fake-transport Node runner/child stopped; no production process touched.

- `TestResults/SandboxSessionRenewalCurrent/session-renewal-api-final.trx`, 26165bytes; SHA256 `c84bc6f60c6eec81d38702a797b59913e05deb87f15dbda8beb6af362f2756a2`.
- `TestResults/SandboxSessionRenewalCurrent/browser-unit-suite-final.log`, 7775bytes; SHA256 `9cdd405c8d7a64042c908bd57b4c1dfa6f4563de8349ad54c30f1a5c8aa77798`.
- `TestResults/SandboxSessionRenewalCurrent/credential-unit-tests-final.log`; final9-case run includes successive rotations with unchanged JWT and changed refresh cookie.

## Reproduced hosted blocker

The exact deployed4434e2c28 passed trusted/untrusted preflight, then issued one owned session with HttpOnly/Lax/path-correct cookie but **Secure=false**. Sealed original response and intent remain in LocalState/COSMIC/SandboxSessionRenewalCurrent; no replacement owner, rotation or provider save occurred. Startup used empty collection initializers, leaving default loopback proxy trust intact and ignoring Railway�s non-loopback forwarded HTTPS scheme. Correction explicitly clears those collections under the existing edge-trust policy; new middleware regression exercises the actual proxy/scheme/cookie chain. Preserve and reconcile the original issuance; do not rerun the original flow command.

## Exact next step

1. Proxy correctionb0b308037 is committed/pushed to Development; exact job e52770a9-42e7-401b-9d08-4ed4b7f1ee05 observed QUEUED. Observe this job; do not restart it. Frontend43af923 stays unpublished until protocol verification.
2. Once that exact job succeeds: python -B Scripts/Sandbox/Verify-HostedSessionRenewal.py --expected-commit b0b3080378c74d1148b1b76b31eb4880363a467d --deployment e52770a9-42e7-401b-9d08-4ed4b7f1ee05 --reconcile-insecure-issuance. This rotates the original sealed session, requiring a secure new cookie, same avatar and revoke/clear. No provider saves or replacement owner. Original pre-rotation fault baseline was never collected; do not claim it was preserved.
3. Publish frontend only after HTTP protocol passes; verify exact HTML and both changed JS assets (versioned URLs). Actual browser interaction remains open while CUA is unavailable; do not ask David to reopen or resume OS control.
4. Update CURRENT_STATUS/provider report/manual/architecture/resource ledgers, then continue Starknet native CQL breadth. Full roadmap remains active.

[Current status](../CURRENT_STATUS.md) · [protocol](../../../Devs/WEB4_SANDBOX_SESSION_AUTH.md) · [resource ledger](../ENVIRONMENT_AND_CLEANUP_LEDGER.md).

Proxy regression run:16passed/0failed/0skipped; TestResults/SandboxSessionRenewalCurrent/session-proxy-final.trx SHA256d2ac7c028fe5b47fdda1529564e32fe9ea3daea862fcd00fff58fa93089dd9cb. The prior15-case proof remains historical. Next: deploy tested proxy correction, then run Verify-HostedSessionRenewal.py with exact new commit/deployment and --reconcile-insecure-issuance. Do not use fresh-session mode on the retained cohort.

Live correctionb0b308037/e52770a9 SUCCESS: original insecure issuance reconciled through normal rotation; Secure=true, same avatar, and two post-rotation fault reads agree. Logout returned an explicit Unauthorized result before revoke/cookie clear. JWT middleware intentionally loads a redacted avatar (RefreshTokens hidden); controller OwnsToken therefore rejects the real owner. Move owner validation to the authoritative refresh-token lookup, retain redaction, add owner/foreign-owner tests. Original revoke.response.dpapi and intent preserved; no revoke retry or fresh avatar. Frontend remains unpublished.

Secure rotation subsequently passed on b0b308037. Logout failed with captured Unauthorized because its request avatar has RefreshTokens intentionally redacted. Coreb835014 now checks the exact lookup owner before any revoke mutation/save;5V2 tests cover redacted owner, foreign user, Wizard, missing and empty identities. API switches to that overload; consumer build pending. Original rejection and live rotation ACKs remain preserved; frontend not published.

Ownership correction consumer verification:16/16API/schema checks,0skips. TestResults/SandboxSessionRenewalCurrent/revoke-api-shipping.trx SHA2565746bbdaa744350648e1af24e229437b232d1dccf688c835c1b6eb6400ebaa82. Core5/5ownership proof retained. Next publish only this correction, observe its exact job, then run Verify-HostedSessionRenewal.py with exact commit/deployment and --continue-rejected-revoke. This requires the sealed original Unauthorized response and journals a new explicit phase; unknown outcomes never qualify.

Published correction: parentd9332469ddf4587ebca3d74ed3ccec914bad2ef4/Coreb835014a16748d745346f1265b0753e911dbd64d; exact deployment9724c407-ac0c-4624-ac5e-fed6c8dec493 observed QUEUED. Do not start a replacement job. After SUCCESS: python -B Scripts/Sandbox/Verify-HostedSessionRenewal.py --expected-commit d9332469ddf4587ebca3d74ed3ccec914bad2ef4 --deployment 9724c407-ac0c-4624-ac5e-fed6c8dec493 --continue-rejected-revoke. Original known Unauthorized rejection, issuance and refresh ACKs must remain; no fresh cohort or replay of prior phase.


## Live lifecycle and page publication complete

Correctiond9332469ddf4587ebca3d74ed3ccec914bad2ef4/Coreb835014, job9724c407 SUCCESS. Original avatar normally rotated again, Secure/HttpOnly/Lax/path-correct cookie verified, same owner retained, corrected revoke succeeded and cleared cookie, known revoked refresh rejected.0provider saves. Original incomplete issuance/rejection retained; completion ACK blocks reruns. No pre-rotation fault baseline existed, so faultScopePreserved=false honestly retained; post-rotation repeated fault reads agree. No real expiry wait or browser interaction claim.

- TestResults/SandboxSessionRenewalCurrent/live-session-protocol.json SHA256af9cdf4e7d4c64b1ba081c9f72b17c24231b369c8a44a8168604862a3acee399.
- Website main9e18b7dedda7c4e6cfaa358fa8987774616deaac pushed; HTML150878bytes SHA2564a046882f2afb01373f2077329cb789fdb3ccd60b55f42c4543c9a695e0cf26a; web4-session.js6533bytes SHA25641f7adf87786fc3071b23377eb1278fb4d41ce6f17b8519b19cc8a97acafc856; cql-playground.js21279bytes SHA2564a3b036211e281941d4815d157a17e880c310707031ef3ce774402fdae644def. All3HTTP200and byte-identical; public,max-age=0,must-revalidate.
- site-publication.json SHA25666a750ebd607c59cba5b5c7cdd9385019d03a9012981ccb72add0e771a413d54. Raw output stays TestResults. Browser5verified/30open. Next Starknet selected release/hosted gates.
