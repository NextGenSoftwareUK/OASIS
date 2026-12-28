# Deep audit batch 8: work log

Findings 10, 20, 28, 32, 38 of the 23 December 2026 deep audit. Branch `fix/audit-batch8-revision-checked`
(OASIS PR 738, OASIS-API-Core PR 60).

| Item | State |
|---|---|
| Guarded record updates (karma, leaderboard scores, settings, GeoNFT counts, HerzID) | Done; Core suite 5879 pass, 0 fail, 5 need live fixtures; HerzID 3/3 |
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

## 23 December 2026: karma history paging (Core)

The karma record keeps at most 199 transactions. At 200 the oldest 100 are written to a page record of their own
(written once, never changed) and then removed from the karma record; nothing is deleted. History and statistics read
the pages; gardening replays of paged-out rewards are still refused a second credit. Full Core suite: 6381 pass, 0 fail,
5 skipped (before merging the latest Development).

Open: the place-visit ledger (`placeVisits.v1`) still lives in the karma record and grows with each visit; the sorted
leaderboard query is not started.

## 2026-12-24 - Release readiness and staging database (Claude)

- Release readiness file updated: known CI fixes, the `OASIS_WEB6_BASE_URL` variable to add, review status per pull request.
- Staging database: owner steps added (`STAGING-DATABASE-2026-12-24` in ACTIONS-FOR-DAVID). Draft pull requests 812 (database name script, dry run passed) and 811 (start only on the primary storage provider, WEB4); merge 812 with 813. Nothing applied.
- Open: CI on 796, 811, 812; leaderboard tests queued behind a build hold; 640, 648, 650, 668, 691 not green; 811 covers WEB4 only.

## 24 December 2026: updates refuse without revision checks

A record update on a provider without revision-checked writes is now refused and writes nothing unless the caller opts in.
Karma and plain settings opt in with the warning; subscription, eggs, leagues and tournaments refuse. Later fix for karma:
separate summed entries. Development merged in; Core 6386 passed, none failed, 5 skipped. WebAPI 2214 passed, 2 failed
only because this worktree has no WEB6 submodule checked out; the GitHub run decides the merge.

## 28 December 2026 (batch 8 builder (Claude))
- #738 (head 80c9676f52, Core 4464640fa7): Core and WebAPI unit tests 0 failed; held until #842 is in. Open: merge
  Development once, one full run including the MongoDB keyed record test.
- Follow-up written on fix/audit-batch8-followups (not compiled or tested): an item used before a lost save reply is
  checked is no longer granted again. It goes in after #738.

## 28 December 2026: B8-3, cost of the GeoNFT status route (batch 8 builder, Claude)

- POST geo-nft-collection-status now reads the collection records in one query and writes nothing. A GeoNFT with no record is worked out from the avatars, read once per request. The record is created by the first collect.
- Cost for 500 never-collected ids: before, one record read and one record write each (1,000 store calls, plus one avatar read); after, one records query and one avatar read, no writes.
- The read no longer needs a store with revision-checked writes; the collect still does.
- Test added for the 500-id case. The two-server race test now creates the record with a first collect. Not compiled or run.
- Open: the one query returns every GeoNFT collection record, so it grows with the number of GeoNFTs ever collected.

- B8-7 (28 December): collect locks are now a fixed set of 256 shared by avatar id, so memory no longer grows with the number of collectors. Not compiled or run.
