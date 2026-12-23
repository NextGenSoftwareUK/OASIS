# Deep audit part 2: fixes work log

Source: `OASISDocs/Audits/Deep-Audit-2026-12-23/REPORT-PART2.md`. Assigned: batches 1 (not finding 4), 2, 4 and 8 to 12 (74 findings).

## Progress: 14/74 findings fixed on a draft PR (none merged or CI-green yet)

| Batch | Fixed | State |
|---|---|---|
| 1 release blockers | 3/3 | Our-World#20, OGEngineClient#17, OASIS#741 |
| 2 no lost XP or items | 8/8 | OASIS-API-Core#63 (merge first), OASIS#745, OGEngineClient#18 |
| 4 shared SDK core and MCP | 0/11 | not started |
| 8 web apps | 0/16 | OPORTAL cache headers (OPORTAL-JS#15) and STARNET hosting rules in progress |
| 9 Our World | 0/9 | not started |
| 10 games and Hub | 0/5 | not started |
| 11 websites and sandboxes | 3/10 | NFTFoundersLandingPage#8, OASISOmniverseSite#3, oasisweb4.com#2 |
| 12 dead code | 0/12 | not started |

## 23 December 2026

- Batches 1 and 2 written. They were pushed before compiling; a local compile and unit test run through the build slot is in progress. Private repos get no CI (GitHub Actions billing, already in ACTIONS-FOR-DAVID).
- Not covered by batch 2: queued use-item and quest progress are not yet kept on disk. Committed game libraries are old, so games need rebuilt libraries to get the fix.
- Our World Android: not compiled (no Unity build here).
- No offline-grant public key is shipped to games, because the matching server key is not confirmed (see ACTIONS-FOR-DAVID).
- Websites: Node tests pass locally; pages not viewed in a browser.
- The app restart zeroed `OPORTAL-JS/.git/config` and some freshly written files in this session's worktree. The config was rebuilt from the existing branches and the files restored from the pushed commit.
