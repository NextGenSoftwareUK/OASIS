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
| Railway dev WEB4-WEB10 | 7/7 on the full key set, two parts each, healthy (14 Dec). Hosted-sandbox publish scripts (Scripts/Sandbox) still read/write one value: Sandy (GPT) |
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
- Two-part Railway variables accepted by the Tech Lead; OASIS#583 and STAR-ODK#30 merged (6e7c465abb). On merged Development: check_dna_key_sync.py 26/26, DNA unit tests 22/22.
- rotate_dna_secret.py (private security folder, not in git) now joins OASIS_DNA_JSON parts before replacing and re-splits on write: continuation parts first with skipDeploys, head last, never splitting the new value; refuses to shrink the part count. 7/7 unit tests (test_rotate_dna_secret.py). Not yet verified against Railway: that VariableUpsertInput accepts skipDeploys.
- Still on hold: Railway dev waits for the Tech Lead to clear the Mongo password rotation and for confirmation that dev runs 6e7c465abb or later; staging and production wait for the next release.

## 2026-12-13

- Resumed (no usage ceiling this weekend). The Mongo rotation has not run yet (the backups are unchanged since 8 Dec); the rotation script handles parts, so dev goes first.
- All 7 dev services run b6d10107df or 1d88828c6c (both contain 6e7c465abb); the WEB7 dev log shows `OASIS_DNA.json written (24976 bytes from 1 part(s))`.
- Dev dry run: +240/241 keys each, WEB4 26,284 -> 35,020 chars, WEB5-WEB10 24,973 -> 33,886, 2 parts each; no existing value changes.
- Blocked: the canary write (dev WEB10) was refused by the session's permission check. Nothing was written. Needs David to approve the Railway dev write in this session (ACTIONS-FOR-DAVID DNA-KEY-SYNC-RAILWAY-2026-12-13).
- David approved the dev write in this session. Wrote all 7 dev services (two parts each; each read back and compared
  exactly). Pre-change copies were kept in the session scratchpad until verification, then deleted.
- WEB5-WEB10 dev: each deployment logs `OASIS_DNA.json written (33889 bytes from 2 part(s))` and answers its health route
  (WEB5 /api/health, WEB6 /v1/health, WEB7-WEB10 /health: all 200). 6/6 healthy.
- WEB4 dev crash-looped: `Sandbox DNA could not be parsed.` Cause: `Docker/host-sandbox-ipfs.cjs` (and the pouchdb and dapr
  hosts, plus some ONODE sandbox/conductor code) read `OASIS_DNA_JSON` from the environment and got only part 1. Rolled
  WEB4 dev back to its exact pre-change single variable (read back identical; a first attempt through a shell pipe
  garbled one non-ASCII character and was rewritten through Node at once). WEB4 dev healthy again (/api/health 200,
  `27169 bytes from 1 part(s)`).
- Fix, OASIS#618: the entrypoints now export the joined DNA as `OASIS_DNA_JSON` and unset the part variables, so every
  reader in the container sees the whole DNA; `railway_release_gate.py` joins parts read from Railway (`joined_dna`).
  Tests: `test_docker_entrypoint_dna.py` (all 7 entrypoints, in the dna-key-sync workflow) and the release gate 19/19.
- Still open for WEB4: the hosted-sandbox publish scripts (`Scripts/Sandbox/`, shared `variables()` / `apply_values` in
  `Publish-HostedSolidConfiguration.py`) compare and write `OASIS_DNA_JSON` as one value. They belong to the hosted
  sandbox track; asked the Tech Lead to route it. WEB4 stays single-part (missing the new keys) until then.
- Master doc conflict (reported by the Messaging session): merging Development into master conflicts in
  `Docs/Devs/OASIS_DNA_Reference.md`. Development's copy is a superset (it has master's MessagingPush section) and its karma
  table is the newer deliberate change (e8e9db823e, 6 December). Resolution at release: take Development's copy whole, then
  run `python3 Scripts/check_dna_key_sync.py --require-submodules` on the release branch. Not pushed to master now: the doc
  describes the part-joining entrypoint, which master only gets with that release.
- Queued (13 Dec): Tech Lead approved OASIS#618; merge when CI is green (checks held by the GitHub billing block), then
  re-apply WEB4 dev as two parts and confirm health. After OASIS#616 (HoloNET sandbox) merges, add
  OASIS.Sandbox.Sidecars.{IPFS,Solid,PouchDB,OrbitDB,Gun,Waku,DuckDB,NATS,Dapr,OpenVINO,HoloNET}=false to every
  environment's DNA (dev HoloNET=true, then remove OASIS_SANDBOX_HOLONET on dev; staging/production on the release).
  Both Railway writes wait for David's yes in this session. Scripts/Sandbox join/split routed to Sandy (GPT).

## 14 December 2026

- OASIS#616 merged (HoloNET sandbox). With David's yes for dev, added its 11 switches
  OASIS.Sandbox.Sidecars.{IPFS,Solid,PouchDB,OrbitDB,Gun,Waku,DuckDB,NATS,Dapr,OpenVINO,HoloNET} = false to dev WEB5-WEB10
  (+11 keys each, 33886 -> 34044 chars, two parts). Read back exact, redeployed, all six health routes 200. 6/6.
  Pre-change copies kept in the scratchpad until verified, then deleted.
- railway-dna-sync.js: --service now takes the short name (WEB5) and fails when nothing matches (it was a silent no-op).
  Commit 04b4999b60 on the OASIS#618 branch.
- OASIS#618: earlier failure was a DNA test fixed on Development (branch updated); then Solution Integrity failed on a
  transient submodule-pin drift (no drift now). CI re-running.
- Still open: WEB4 dev (full key set as two parts, then Sidecars.HoloNET = true and remove OASIS_SANDBOX_HOLONET) waits
  for #618 to merge and deploy. Staging/production on the release.
- BACKUP DEV and LIVE: +19 keys each (the #616 Sidecars set and others added on Development since 13 Dec); values and
  comments unchanged, dated .bak beside each. check_dna_key_sync.py: 26/26 copies match.
- sync-dna-copies.js fixed (commit 53b32b8603 on the #618 branch): it wrote Railway dev OASIS_DNA_JSON as one value, which
  would break services now split into parts. It now writes local files only; railway-dna-sync.js is the one Railway
  writer. Its WEB4 key read joins parts and names the project/environment; absent local copies are reported by name.
- OASIS#618 merged (2ade4ddec6) on the Tech Lead's approval with 2 of 60 checks red, both pre-existing on Development and
  not from #618: Solution Integrity (NostrSandboxSeed.csproj in no solution; ignore entry in #619, ce5592e2) and the
  coverage no-drop gate (ten providers below baseline; Tess's PR 638 adds their test projects to the coverage run).
- Next: once WEB4 dev runs a build from 2ade4ddec6 or later, write its full DNA as two parts, set
  OASIS.Sandbox.Sidecars.HoloNET = true, remove OASIS_SANDBOX_HOLONET, then confirm health.
- WEB4 dev done: +251 keys, two parts (36,062 bytes joined), OASIS.Sandbox.Sidecars.HoloNET = true, OASIS_SANDBOX_HOLONET
  (was true) removed. Read back exact; deployment 94fa4bdc2d logs "from 2 part(s)", /api/health 200, no parse error.
  Railway dev is 7/7. Pre-change copy deleted after verification.
- railway-dna-sync.js gains --set Dotted.Path=json (one existing scalar, in place, verified): OASIS#640.
- Left: staging and production on the next release (normal release hold); Scripts/Sandbox join/split (Sandy (GPT));
  OASIS_DNA_Reference.md on master taken whole from Development at the release merge.
- Exposed HerzId QEA seed (EXPOSED_SECRETS item 4): blanked in all 24 DNA copies that held it (22 OASIS, OASIS#648; 2 STAR
  templates, STAR-ODK#38). QeaSealService no longer falls back to the JWT secret or a fixed string: empty seed = clear
  error, register/verify return 503 (QeaSealServiceTests 4/4). Scan of every public DNA copy: no other real secret.
  HerzId.Enabled is false on live dev/staging/production and no HerzID was ever issued, so the rotation needs no
  re-seal (HerzID doc section 10, with a re-seal design for later). Railway untouched; David rotates.
- Open: merge #640, #648, STAR-ODK#38 when CI is green; then STAR gitlink + manifest; HerzID doc to master.
- 14 Dec: HyperDriveMode default -> OASISHyperDrive2 (WEB4 needs session-bound tokens, V2 only). C# default, empty
  normalisation, all 24 OASIS copies (OASIS#650), 2 STAR templates (STAR-ODK#39), DEV/LIVE backups. Guard test added.
  Open: staging WEB4-10 still Legacy -> needs David's yes + his staging Mongo rotation first.
- 15 Dec (staging HyperDriveMode, David approved in this session): OASIS.HyperDriveMode Legacy -> OASISHyperDrive2 in
  OASIS_DNA_JSON on staging WEB4-WEB10, only that value changed (read back each, 1 part, no keys added), all 7
  redeployed. Health 200 on all 7 (WEB4 is /api/health). Signed-in call NOT tested (no staging test account here).
  Staging logs show ACCESS_LOG_OVERRIDE_REFRESH_FAILED MongoCommandException on WEB4: not from this change; likely the
  new Atlas user lacking access to a database, part of the holon conversion the Tech Lead is tracking.
  Tool: railway-dna-sync --set-only (on #640 branch, 1b78e886a6). Production untouched (on hold).
- Still staging/prod short of the full key set: staging ~93 keys, production ~113-120 keys (dry run 15 Dec). Writes
  wait for the Tech Lead's hold on production and a go-ahead for staging.
- Stopped at the 88% usage ceiling (15 Dec). Open: merge #640, #648, #650, #653 when green; docs to master at release.
- 15 Dec (full key set on staging, started at David's word, then paused by him "till we get more tokens"): staging WEB5
  written with the full set (+94 keys, 2 parts, read back OK) and redeploy requested; the new deployment was still
  queued, so WEB5 health after the change is NOT yet confirmed (the 200 seen was the previous deployment). Rollback
  source for WEB5: scratchpad stg2 backup (left in place until WEB5 is confirmed healthy, then delete).
  Not done: staging WEB6-WEB10 (same command, one service at a time, check health between); staging WEB4 and
  production WEB4 must wait for a master build that includes #618 (staging/prod build from master, which lacks it) or
  they crash-loop on two parts; production is on the Tech Lead's hold (new Atlas user cannot reach billing/outbox).
- 20 Dec: resumed. #640, #648, #650 merged up with Development (#653 pin fix in). Staging WEB5 confirmed healthy on the
  two-part DNA (deployed, 200, no DNA parse errors). Staging WEB6-WEB10 written with the full key set (+94 keys, 2 parts,
  read back OK each) and redeploy requested; health after the builds not yet confirmed. Staging WEB4 and production
  still short (see 15 Dec entries).
- 20 Dec: "ledger" job failing on every Development push (7 runs): root cause is ac43e678ee (opt-in native tests now fail
  instead of skip) meeting the Hedera contract step, which runs the whole test class without COSMIC_HEDERA_PUBLIC_SOURCE.
  Fix: OASIS#664 excludes TestCategory NativeEngineFixture from that step (as coverage.yml does).
- 21 Dec: OASIS.Email.PasswordResetReturnHosts (4 hosts, audit B17, PR 689/690) to the live DNA. Built merge.add() and
  railway-dna-sync --add (+7 node tests in dna-key-sync, branch work/dna-add-key). Dry run dev: +1 key per service
  (+146 chars), still 2 parts, every other value verified unchanged. Local BACKUP DEV and LIVE updated (.bak beside).
  Live write to dev and prod NOT done: waiting for David's yes in this session. Prod stays on the Tech Lead's hold.
- 21 Dec (David: "yes write dev"): OASIS.Email.PasswordResetReturnHosts added to OASIS_DNA_JSON on dev WEB4-WEB10 (7/7),
  +1 key and +146 chars each, still 2 parts, written with --skip-deploys (no redeploy), read back OK, every other value
  verified unchanged; a second dry run shows 7/7 already complete. Not printed. Scratch DNA backups deleted.
  Production NOT written (needs David's yes and the Tech Lead's hold lifted; prod DNA is single-part today, adding
  this one key keeps it single-part).
- 21 Dec (Tech Lead, audit D-18/FB-RST-2): production and staging PasswordResetReturnHosts = 3 bare hosts
  (oportal, portal, piper; no dev.oportal). Dev keeps 4. Local BACKUP LIVE set to the 3-host value. Prod/staging
  write still waits for David's yes and the prod hold: use railway-dna-sync --add with the 3-host value.
- 22 Dec (David: "yes"): OASIS.Email.PasswordResetReturnHosts (3 bare hosts) written to production WEB4-WEB10 and staging
  WEB4-WEB10 (14/14), read back OK, only that key added, part counts unchanged (prod 1 part, staging WEB4 1, WEB5-10 2),
  no redeploy (--skip-deploys): takes effect at next deploy. Dev has 4 hosts. Scratch backups deleted.
- 22 Dec (David: "yes", "make sure all are in sync"): full key set written to staging WEB4 (+93) and production WEB4 (+120) and
  WEB5-WEB10 (+113 each), 2 parts each, no redeploy, read back OK, existing values unchanged. Final dry run: dev 7/7,
  staging 7/7, production 7/7 already complete (21/21). Services pick the keys up at next deploy (images join parts: #618 is on master).
  Scratch backups deleted.
- 23 Dec: local tests run for the five open PRs (CI was stalled), results posted as comments: 640 key check 24/24; 648 Qea 4/4 +
  DNA 23/23; 650 DNA 24/24; 668 Blockscout 10/10; 691 node 7/7. Build outputs cleaned. Disk/memory then ran short, so no more local builds.
- 23 Dec: documentation of each key. Every setting now has a description from a comment above its property in the typed DNA
  classes: 1011/1011 (was 264/1011). The key index in OASIS_DNA_Reference.md has a Description column and a documented count;
  check_dna_key_sync.py now fails when a key has none (PR 728, branch work/dna-key-docs). Not built locally (comments only); CI
  runs the DNA tests. Railway DNA: staging and production full key set and the reset-hosts key written 21/21 on 22 Dec.
