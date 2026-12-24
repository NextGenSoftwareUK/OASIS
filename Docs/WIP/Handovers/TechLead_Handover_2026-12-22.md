# Tech Lead handover, 22 December 2026

Start a fresh Tech Lead session from this note. Keep replies short and send none for no-news events.

## Rules that matter now
- Lean token use: no orchestrator sessions, no agent-to-agent chatter, no timers, no "nothing new" replies (memory: no-orchestrator-sessions).
- Stop at 88% of each 5-hour window. Weekly cap off until David says. Keep the cap of 3 concurrent builds (Scripts/TestHosts/with_build_slot.sh).
- Push only literal 40-hex SHAs from `set -euo pipefail` scripts. Run local gitleaks before pushing security branches (CI gitleaks is billing-blocked).
- Railway deploys: `py -3 Scripts/Railway/deploy_production.py --env production --commit <sha> "WEB4 OASIS API" ...` (WEB4 first, WEB7 last; the script refreshes the CLI token itself).

## State
- Production: release-2026-12-21-5 is live, master 326d458806. WEB4-WEB10 SUCCESS, health 200, all SLEEPING when idle. Release PR 694 merged.
- Third security audit (session local_4a472589, Opus): in report-only mode. Running workers finish their current item and stop. It will send ONE message with the OASISDocs report path/commit and the finished branches + SHAs, addressed to the OLD Tech Lead; David relays it, or read the report in OASISDocs. Don't message it except once to redirect its final message to you.
- Two live Criticals (PB-4 wallet key ciphertext in replies, PB-3 NFT export to any path) are fixed on the audit integration branch (`integration/audit3-fixes`), not yet in production. Ship them in a quick release as soon as they're merged and verified.

## Next steps
1. When the audit report arrives: run local gitleaks on each finished branch, push them, open one PR per repo, merge to Development once CI shows only known failures.
2. Start ONE Sonnet session to build the remaining batches from the report, one at a time (B20b stale-save refusal, round-2 items, B22a fix round incl. FB-9 privacy settings and OLAND parcel release, B25b round 2). Opus only reviews crypto/key work.
3. Quick production release with the Critical fixes, then the normal Friday release.
4. Then start the Opus xhigh deep audit (performance, lean design) as REPORT ONLY (memory: deep-audit-after-security).

## Waiting on David
- Yes in the DNA session for production `OASIS.Email.PasswordResetReturnHosts`.
- Read-only check of `OASIS.Security.Oidc.Enabled` and `OASIS.Email.OASISWebSiteURL` (must be plain https) in production and staging: `py -3 Scripts/Railway/check_dna_flag.py <path> production staging`.
- Admin-merge of Core PR 41 and STAR ODK PR 41 (unblocks Warp PR 672).
- Whether to resume paused sessions (Cosmo, Warp, Tess, Atlas, sign-in with OASIS, HoloNET sandbox).
- Railway edge IP range for the trusted-proxy list (from B22b), new DNA keys listed in the audit report.

## Small open defects
- WEB6 health path returns 404; WEB4 still tries the removed Neo4j service; WEB6/WEB10 log unsigned calls as errors.
- Branches `hotfix/idle-sleep-2026-12-20` (OASIS and Core) not in master by ancestry; check before deleting.
- Uncommitted: Scripts/Railway/check_dna_flag.py and deploy_production.py (commit them); railway-sleep docs commit c60208575e never pushed.

## Sessions you now coordinate (message with SendMessage, `to` = id)
They were started by the old Tech Lead, so their turn-end notes still go to it. Ask each to report to you by message instead when you first contact it. Only the audit is working; the rest are paused or done.
- Third security audit (Opus, report-only): local_4a472589-6dea-45b2-b21e-7764b939c93d
- Sign-in with OASIS avatar (Sonnet, paused): local_7d414b2a-32a0-40ea-9f11-db75df8fb774
- OPORTAL Opus (idle): local_0f840ed6-b7db-4173-836d-fcd87fff4edd
- STARNET seed script / games (idle): local_dfedcff5-116e-420c-98dc-96c115d8bd0d
- HyperNET pitch (idle): local_0921a723-9224-47c6-aa43-4915c6e22ba0
- Railway idle sleep (done; ask it for production checks): local_e3e75f3d-bc3e-4cc4-a76f-2c1baa77d612
- DNA sync (paused; needs David's yes for prod reset hosts): local_818ea555-256b-4a79-9292-ca3fed50d6aa
- HoloNET sandbox (paused mid stage 4): local_77e0f0e3-487f-4022-bd34-7db52752ea0c
- WEB4 sandbox (paused): local_140df0de-9524-49c3-8a06-1478fb0364d5
- Three databases (paused): local_19ef7518-b22b-424d-a7c4-9c0ae3b0f2ef
- Cosmo / COSMIC (paused): local_b3a3f3cc-859c-4b61-98e8-9bfe9511093b
- Warp / HyperDrive (paused): local_461c32d0-98a1-4fa9-9c30-27fe42a83907
- Tess / TestHarness (paused): local_260b2094-96cb-4d25-bb70-12ea05404223
- Atlas / provider completeness (paused): local_dc74d2d5-09a6-46fc-b2d6-3affc256e46e
- Messaging (done): local_51014f22-b1bc-4297-8efc-e124ac9dfa71
- Leela WEB6: CLIENT ONLY, never use for OASIS: local_5bb95ce8-a455-4dd9-aa10-d61208b78beb

## 23 December 2026 (Tech Lead (Claude)): live changes

| What | Where | Result |
|---|---|---|
| Avatar save keeps hidden fields (2df146fc79) | Production WEB4 | Live, health 200 |
| Password layer switch corrected (a layer was on without a key) | All 7 APIs on dev, staging, production | Read back, all other settings identical; production kept its running commits |
| Staging replication list set to SQLite only | Staging, 7 APIs | Read back; staging was rebuilt on master 8f26dc741a |
| RecordIdKey copied from WEB4 | WEB5 and WEB6 on dev, staging, production | Matches WEB4; loads at the next deployment |
| PR 713 merged to Development (61085d77af) | Dev | WEB4 crashed at startup from about 18:35 UTC; put back on 5ce90e4dcf, health 200. WEB5 to WEB10 run be8b26ead9, all healthy |

Lessons:
- A Railway variable write rebuilds the newest commit of the branch, not the running one. Write with `set_dna_value.py --no-deploy`, then deploy the running commit with `deploy_production.py`.
- Health paths: WEB4 and WEB5 `/api/health`, WEB6 `/v1/health`, WEB7 to WEB10 `/health`.
- 713 was merged before its CI had run and the startup test missed the crash. Don't merge again before the real-database lanes pass.

Open: the 713 startup fix (until it lands, any code push to Development can take dev WEB4 down again), password fix PRs 756 and Core 67, 713's CI before it can join a release.
