# DNA key sync work log

Goal: every copy of the OASIS DNA has one key set (setting names; values differ per environment), each key has a typed
default in the DNA classes and is documented, and a check fails on drift. Names only: no secret value is printed, moved or
changed. Rules and tooling: `Docs/Devs/OASIS_DNA_Reference.md`, section "Keeping the DNA copies in sync".

## Progress

| Copy | Status |
|---|---|
| Key set agreed: template + the keys only Railway had (`IsProduction`, `HoloOASIS.BaseSTARPath`, HyperDrive `ProviderConfigs`, `CostConfig.ProviderCosts`, `GeographicConfig.Regions`, `SecurityConfig.SecurityHeaders`) | done, 1134 keys |
| Typed C# property for every template key (`DnaKeySetTests`) | done (added `IsProduction`, `BaseSTARPath`, ZkSync/Linea/Scroll/XRPL settings classes) |
| Every key documented (generated key index in the reference doc, checked by the script) | done |
| Repo copies with the exact key set (Default, Development, Native EndPoint and ONODE.Core harnesses) | 4/4 |
| STAR ODK copies (STARDNA Default, NuGet OAPP template) | 2/2 on STAR ODK branch `work/dna-key-sync` (641e1c5), PR pending |
| Provider test-project copies (every key; their own extras kept) | 18/18 |
| `C:\Source\BACKUP` DEV and LIVE (comments kept, dated `.pre-2026-12-08.bak` beside each) | 2/2 |
| Railway dev WEB4-WEB10 | 0/7: waits for the dev image with the part-joining entrypoint |
| Railway staging WEB4-WEB10 | 0/7: waits for a release carrying the entrypoint (staging deploys only on release) |
| Railway production WEB4-WEB10 | 0/7: same as staging |
| `OASIS_DNA_SYSTEM.json` | not applicable: encrypted system DNA, not JSON by design |
| Check script + CI (`Scripts/check_dna_key_sync.py`, `.github/workflows/dna-key-sync.yml`) | done |

## 2026-12-08

- Compared key names across all copies. Reference had 997 keys; every Railway copy (21) had the same 137 extra keys, so the
  template had drifted from what runs. Adopted them into the template (non-secret config dictionaries; the four
  `ApiKey`/`SecretKey` entries are `null`). Template now 1134 keys.
- Rebuilt `OASIS_DNA.Development.json` and the Native EndPoint and ONODE.Core harness copies on the template key set,
  keeping each copy's values for every key the template has. Dropped keys the DNA classes never read: `Logging`,
  `AllowedHosts`, `CurrentLiveVersion`, `CurrentStagingVersion`, `OASISVersion`, `HoloOASIS.ConnectionString`; the harness
  `Neo4JOASIS` values moved to `Neo4jOASIS`. The Native EndPoint copy is now strict JSON (its comments are gone).
- Added the missing keys to the STAR copies, the 18 provider test-project copies and both backups by text insertion
  (comments and every existing value unchanged, verified per file).
- `DnaKeySetTests` deserialises the template with missing-member errors: it found four providers in the template with no
  C# property (ZkSync, Linea, Scroll, XRPL); added typed settings classes with the template defaults. DNA unit tests 22/22.
- Railway: the merged DNA is 33,600 to 34,750 characters and Railway refuses a variable over 32,768 (probed on dev with a
  throwaway variable; it was rejected, nothing written). Root-cause fix: `Docker/entrypoint*.sh` now join
  `OASIS_DNA_JSON`, `OASIS_DNA_JSON_2`, ... in order (tested with sh and dash, including values with `$`, quotes and
  backslashes). `Scripts/DnaSync/railway-dna-sync.js` inserts only the missing keys as compact JSON, verifies no existing
  value changes, splits at 32,000 characters, writes, reads back and compares. Dry run on all 21 services passes.
- Open: merge the OASIS and STAR ODK PRs; once dev runs the new image, apply dev (`--env dev --apply --image-joins-parts
  --redeploy`) and check health; staging and production after the next release carries the entrypoint.
- Found, not changed (security programme owns secrets): the public template has a non-empty
  `OASIS.Security.HerzId.QeaPrivateSeed`. Reported to the security audit session.
- Fixed: `Scripts/DnaSync/sync-dna-copies.js` defaulted to a backup folder that does not exist (`C:/Source/BACKUP/BACKUP`).
- Railway writes on hold at the Tech Lead's request (Mongo connection string moving to a Railway shared variable). Nothing had been written to any OASIS_DNA_JSON. Resume dev, then staging, then production when the Tech Lead says Railway is clear; re-run the dry run first so the merge starts from their new values.

## 2026-12-14 (OIDC client registry)

- New keys under `OASIS.Security.Oidc`: `AuthorizationCodeLifetimeSeconds` (default 60) and `Clients` (default `[]`; each client has `ClientId`, `Name`, `ClientSecretSha256` and `RedirectUris`). Typed defaults in `OidcSettings` / `OidcClientSettings` (`OASISDNA.cs`); documented in `Docs/Devs/OASIS_DNA_Reference.md`.
- Added to every JSON copy: `Default/OASIS_DNA.json`, `OASIS_DNA.Development.json`, the Native EndPoint and ONODE Core harness copies, the provider TestProjects harness and IntegrationTests copies, and the STAR ODK DNA template and the STAR OAPP console template (STAR ODK submodule, branch `security/oidc-signin-checks`). `OASIS_DNA_SYSTEM.json` is encrypted and not applicable.
- Not done: Railway `OASIS_DNA_JSON` (an agent cannot write it); see `OIDC-CLIENTS-2026-12-14` in ACTIONS-FOR-DAVID.md.
- Also changed the same day: `/oauth/authorize` and `/oauth/token` serve only registered clients with exact redirect URIs, single-use codes and new refresh tokens; STAR `beam-in` and `ignite` check the password through the Core sign-in; the second sign-in step is scoped by a verified app (id and key) instead of the bare `X-OASIS-App-Id` header; the NFT export routes no longer take a server path; the MCP result filter keeps true/false flags such as `hasPassword`.

## 2026-12-14 (OIDC review)

- Removed `OASIS.Security.Oidc.AccessTokenLifetimeSeconds` from the DNA class and every copy (22 in this repo, 2 in STAR ODK). The OAuth access token is now the avatar's WEB4 session token, so its lifetime is `JwtTokenExpirationMinutes`; the key was no longer read. Railway: the key may stay in `OASIS_DNA_JSON` (unknown keys are ignored); see `OIDC-CLIENTS-2026-12-14`.
- `C:\Source\BACKUP` DEV and LIVE: replaced `AccessTokenLifetimeSeconds` with `AuthorizationCodeLifetimeSeconds` (60) and `Clients` (`[]`), key names and default values only. `Oidc.Enabled` is `false` in both.
- The generated key index in `Docs/Devs/OASIS_DNA_Reference.md` was stale (1142 keys, hand-edited client rows); regenerated with `--write-doc` (1143 keys). The client fields are documented in the new `OASIS.Security.Oidc` section above the index.
- Open: `check_dna_key_sync.py` reports the STAR ODK copies and both backups with 11 extra `OASIS.Sandbox.Sidecars.*` switches. Development's reference template has them; this branch's base predates them, so it clears when the branch takes Development. Not caused by the OIDC work.
