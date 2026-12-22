# Tech Lead handover, 22 December 2026

Start a fresh Tech Lead session from this note. Keep replies short and send none for no-news events.

## Rules that matter now
- Lean token use: no orchestrator sessions, no agent-to-agent chatter, no timers, no "nothing new" replies (memory: no-orchestrator-sessions).
- Stop at 88% of each 5-hour window. Weekly cap off until David says. Keep the cap of 3 concurrent builds (Scripts/TestHosts/with_build_slot.sh).
- Push only literal 40-hex SHAs from `set -euo pipefail` scripts. Run local gitleaks before pushing security branches (CI gitleaks is billing-blocked).
- Railway deploys: `py -3 Scripts/Railway/deploy_production.py --env production --commit <sha> "WEB4 OASIS API" ...` (WEB4 first, WEB7 last; the script refreshes the CLI token itself).

## State
- Production: release-2026-12-21-5 is live, master 326d458806. WEB4-WEB10 SUCCESS, health 200, all SLEEPING when idle. Release PR 694 merged.
- Third security audit (session local_4a472589, Opus): in report-only mode. Running workers finish their current item and stop. It will send ONE message with the OASISDocs report path/commit and the finished branches + SHAs. Don't message it.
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
