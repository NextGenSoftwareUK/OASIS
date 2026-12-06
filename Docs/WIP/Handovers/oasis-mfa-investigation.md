# OASIS staff sign-on: does it support multi-factor authentication? (PIPER M6 Q8)

Read-only investigation. No code changed, nothing pushed. Date: 2026-11-12. Checked against OASIS `Development` (parent 061ceca / Core 0844470).

## Plain-language summary (for Hailey)

**No. OASIS sign-in is username + password only today.** There is no authenticator-app code, no emailed or texted one-time code, no recovery codes and no "trusted device" feature anywhere in the sign-in path (WEB4 REST, gRPC, or the other WEB APIs). The only trace is a leftover entry in a list of public URLs (`/api/avatar/verifyemail2factor`) that has no controller behind it.

It can be added in OASIS for every app, switched on per person (off by default so nothing existing breaks). Recommended: authenticator-app codes (TOTP) with one-time recovery codes. Rough size: about 8 to 10 days of OASIS work plus about 3 days for PIPER's own screens and 1 to 2 days for the JS package and docs. Until then, PIPER staff protection rests on strong passwords, the per-IP rate limit and PIPER's own role checks.

## Evidence (technical)

Searched all C# in the parent repo and submodules for totp, 2fa, mfa, multi-factor, authenticator, recovery code, otp, one-time code.

* Only hit: `/api/avatar/verifyemail2factor` in the `PublicPaths` list of the API key middleware: `ONODE/.../Middleware/ApiKeyMiddleware.cs:17`, and copies in `WEB7/.../ApiKeyMiddleware.cs:16`, `WEB8`, `WEB9`, `WEB10`. No controller, route or manager method implements it (searched every file type). It is unused scaffolding.
* Sign-in paths that issue a JWT, none with a second step:
  * `POST api/avatar/authenticate` -> `AvatarAuthController.Authenticate` (line 333) -> `AvatarManager.AuthenticateAsync(username, password, ip)` (`AvatarManager-Auth.cs:120`) -> `ProcessAvatarLogin` (password check) -> `GenerateJWTToken` (line 170). The JWT and refresh token are returned in the same response.
  * gRPC `AvatarGrpcService.Authenticate` (line 49) calls the same method.
  * `POST api/avatar/authenticate-did` (line 449; `AuthenticateDIDAsync`, `AvatarManager-Auth.cs` ~line 290-335): a second, password-free way to get a JWT by signing a challenge with a DID key. Any MFA must cover this too or it is a bypass.
  * `POST api/avatar/refresh-token` (475) and `authenticate-token` (400): reissue from an existing token/refresh token. Fine if MFA is enforced at first login, but refresh must not mint a stronger session than the original.
  * Password reset: `forgot-password`, `validate-reset-token`, `reset-password` (553-625), email-link based. This is the account-recovery path: whoever controls the mailbox can reset the password, so it would also bypass a second factor unless reset also requires it (or MFA is reset only by a Wizard).
* Brute-force controls today: only a per-IP sliding-window rate limiter (`Startup.cs:792`, driven by `OASISDNA.OASIS.Security.RateLimiting`, off unless enabled). No per-account lockout or failed-attempt counter (searched lockout / failed login / access failed).
* No avatar fields for MFA (no secret, enabled flag, recovery codes).
* JS client: `@oasisomniverse/web4-api` `Auth.js:30` calls `avatar.authenticate({Username, Password})` and expects `jwtToken`/`refreshToken` in the same reply, so any new second step must be a new, opt-in response that old clients simply never see.

## Recommended design

1. **Factor:** TOTP (RFC 6238, 30 s, 6 digits, +/-1 step window) with a QR/otpauth URI at enrolment, plus 10 single-use recovery codes (stored as bcrypt/SHA-256 hashes, shown once). Optional later: emailed one-time code using the existing email sender.
2. **Per avatar opt-in, off by default.** New avatar fields: `MfaEnabled`, encrypted `MfaSecret`, hashed `MfaRecoveryCodes`, `MfaLastUsedStep` (replay guard). Per-app enforcement: a DNA/app setting `Security.Mfa.RequiredForAvatarTypes` (e.g. Wizard/staff) and an app-account flag so PIPER can require it for its staff only. Global switch `Security.Mfa.Enabled` (default false).
3. **Hook in authenticate:** after the password check, if the avatar has MFA on (or the app requires it) return HTTP 200 with `requiresMfa: true` and a short-lived (5 min), single-use `mfaChallengeToken`, and **no JWT/refresh token**. New `POST api/avatar/authenticate-mfa {mfaChallengeToken, code | recoveryCode}` verifies and then issues the JWT exactly as today. Same gate in gRPC and `authenticate-did`; refresh-token keeps working from a session that already passed MFA.
4. **Management endpoints:** `POST api/avatar/mfa/enrol` (returns secret/otpauth, not yet active), `.../mfa/confirm` (verify first code, activate, return recovery codes), `.../mfa/disable` (needs password + code), `.../mfa/recovery-codes/regenerate`, plus a Wizard-only reset for lost devices.
5. **Secrets:** encrypt the TOTP secret at rest with the existing OASIS encryption key facility; never log codes, secrets or challenge tokens; constant-time compare.
6. **Rate limiting / lockout:** max 5 wrong codes per challenge then the challenge dies; per-avatar failed-code counter with exponential cool-down (new, no per-account lockout exists today); reuse the per-IP limiter on the new endpoints.
7. **Audit:** record enrol, confirm, disable, recovery-code use, failed attempts and Wizard resets through the holon audit trail / avatar history (the new generic audit trail endpoint can display them).
8. **Tests:** unit tests for TOTP window/replay, challenge expiry/single-use, recovery code single-use, enforcement rules, DID/gRPC gate, and a regression test proving avatars without MFA authenticate exactly as before.
9. **Client compatibility:** old apps and the current JS package keep working for avatars without MFA. The JS package gets `authenticate()` returning `{requiresMfa, mfaChallengeToken}` and a new `verifyMfa(token, code)`; apps that ignore it simply cannot sign in MFA-enabled accounts (which is the intended failure mode).

## Estimate (working days)

| Piece | Days |
|---|---|
| OASIS server: model/fields, TOTP + recovery codes, challenge flow in authenticate/gRPC/DID, enrol/confirm/disable/reset endpoints, per-avatar + per-app enforcement, lockout, audit, tests | 8 to 10 |
| `@oasisomniverse/web4-api` JS package (authenticate step, verifyMfa, enrol helpers, types, release) | 1 |
| Docs, API reference, learn/docs sites, Postman (repo + OPORTAL-JS dev and main) | 1 to 2 |
| PIPER: login screen second step, staff enrolment/recovery-code screen, piper-server handling of the challenge response, Wizard/SA reset flow | 3 |
| **Total** | about 13 to 16 |

A cut-down version (TOTP only, no per-app enforcement, no email option) is about 6 to 7 days server + 1 JS + 1 docs + 2 PIPER.

## Security risks to design around

* **Account recovery bypass:** forgot-password by email defeats MFA unless reset also needs the second factor or leaves MFA on; lost-device reset must be Wizard-only and audited.
* **Second login path:** `authenticate-did` (and gRPC) must be gated or MFA is bypassable.
* **Replay:** a TOTP code is valid for its window; store the last accepted time-step and reject reuse. Challenge tokens single-use and short-lived.
* **Brute force:** 6-digit codes are guessable without attempt limits; today there is no per-account lockout, so add it (this also helps plain password guessing).
* **Secret exposure:** secret must be encrypted, shown only at enrolment, excluded from avatar load/HideAuthDetails outputs, logs and replication to other providers (HyperDrive replicates avatars; treat the secret like the password hash).
* **Downgrade:** disabling MFA must require password plus a code; refresh tokens must not outlive a disable/reset (revoke on change).
