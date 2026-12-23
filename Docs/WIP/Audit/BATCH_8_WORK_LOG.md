# Deep audit batch 8: work log

Findings 10, 20, 28, 32, 38 of the 23 December 2026 deep audit. Branch `fix/audit-batch8-revision-checked`
(OASIS PR 738, OASIS-API-Core PR 60).

| Item | State |
|---|---|
| Guarded record updates (karma, leaderboard scores, settings, GeoNFT counts, HerzID) | Done; 165/165 targeted Core tests pass; full Core suite and HerzID tests not yet run |
| Sorted, indexed, paged leaderboard query | Not started |
| Karma history moved out of the rewritten record, read in pages | Not started |
| Settings migration (finding 20) with dry run; running it needs David | Not started |
| Provider call timeout 99 s -> 15 s | Done in repo copies; Railway step in ACTIONS-FOR-DAVID; STAR-ODK PR 50 open |

## 23 December 2026 (Claude)

- Added one helper that chooses revision-checked writes or a single-instance-safe save by provider capability
  (`Docs/Devs/CONCURRENT_RECORD_UPDATES.md`).
- HerzID's counter record id was not a valid GUID, so no number could be issued. Fixed.
- First local run found: synchronous saves going through async calls, save warnings dropped, leaderboard failures
  not reported on the karma result. All fixed; two tests had wrong fixtures and were corrected.
- Open: avatar saves have no revision check; the authentication provider lock (CDRIFT-9) is unchanged.
