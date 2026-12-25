# Deep audit batch 8: work log

Findings 10, 20, 28, 32, 38 of the 23 December 2026 deep audit. Branch `fix/audit-batch8-revision-checked`
(OASIS PR 738, OASIS-API-Core PR 60).

| Item | State |
|---|---|
| Guarded record updates (karma, leaderboard scores, settings, GeoNFT counts, HerzID) | Done; Core suite 5879 pass, 0 fail, 5 need live fixtures; HerzID 3/3 |
| Sorted, indexed, paged leaderboard query | Done; local tests pass, CI pending |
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

## 24 December 2026: sorted leaderboard query (branch feat/leaderboard-query, stacked on batch 8)

One system-owned holon per board, season and avatar replaces the single growing season record. Typed-query stores sort,
page and count; other stores use the same holons sorted in Core (up to 10,000, then a clear error). The public entry no
longer carries `Stats`, `Metadata`, `GainDay` or `GainToday`.

Release note: **existing leaderboards start empty.** Old season records are left untouched and are not read (no live
users; no migration). No finished season is shown anywhere or decides a reward.

Open: Core has no per-type version-history switch (versioning is provider-wide), so entries follow the provider's
setting. `rankChange`/`previousRank` are no longer computed and are returned as `null`. MongoDB reads change, so the bounded Atlas smoke workflow
(`mongo-atlas-smoke.yml`) must pass before this is deployed.

Tested: Core unit tests 6394 passed, 0 failed, 5 skipped. Two faults found and fixed first: the GraphQL lines hiding
the private fields did not compile, and stores without typed queries showed only the caller's own entries.

## 24 December 2026: updates refuse without revision checks (OASIS#738, Core#60, merged into the leaderboard branch)

Tech Lead decision: a record update on a provider without revision-checked writes is refused and writes nothing unless the
caller opts in. Karma and plain settings opt in with the warning; subscription, eggs, leagues and tournaments use
`SaveProtectedSettingAsync` and refuse. MongoDB, SQLite and Neo4j have the capability. Later fix for karma: separate
summed entries. Tested locally: Core 6386 passed on batch 8 and 6399 on the leaderboard branch, none failed, 5 skipped;
HerzID counter 4 of 4. Both pushed; the GitHub runs still decide the merge.
## 2026-12-24 - Release readiness and staging database (Claude)

- Release readiness file updated: known CI fixes, the `OASIS_WEB6_BASE_URL` variable to add, review status per pull request.
- Staging database: owner steps added (`STAGING-DATABASE-2026-12-24` in ACTIONS-FOR-DAVID). Draft pull requests 812 (database name script, dry run passed) and 811 (start only on the primary storage provider, WEB4); merge 812 with 813. Nothing applied.
- Open: CI on 796, 811, 812; leaderboard tests queued behind a build hold; 640, 648, 650, 668, 691 not green; 811 covers WEB4 only.

## 24 December 2026: updates refuse without revision checks

A record update on a provider without revision-checked writes is now refused and writes nothing unless the caller opts in.
Karma and plain settings opt in with the warning; subscription, eggs, leagues and tournaments refuse. Later fix for karma:
separate summed entries. Development merged in; Core 6386 passed, none failed, 5 skipped. WebAPI 2214 passed, 2 failed
only because this worktree has no WEB6 submodule checked out; the GitHub run decides the merge.

## 25 December 2026: brought up to date after #831 (Claude)

- Merged Development (263ace36ba, #831) into the #738 branch and pushed once (b1a8be2caf, Core 55949da). Pins validated; nothing built locally (David's PC limit), CI is the check.
- Merged that into the leaderboard branch (#796, a53ecd014d, Core d2413e3); its two old CompetitionManager leaderboard tests stay removed (replaced by LeaderboardTests).
- Open: #738 CI result; then update and merge #640, #648, #650, #668, #691 (red on runs from before #708/#709 merged); take #796 out of draft after #738 lands.

## 25 December 2026: queue cleared, pull requests updated (Claude)

- #738: provider-I/O manifest updated for the new manager methods, current Development (b223a019ed) merged in, pushed (368be0d54b, Core 252ed9e).
- #640 (43aeaff5ef) and #648 (9b66eeed0d) updated with current Development and pushed. #650, #668, #691 follow once these clear.
- Prepared merges are also on backup/* branches. Coverage does not need to be green (Development is below the baseline, per the Tech Lead).
- Open: CI results and exact green SHAs to the Tech Lead; take #796 out of draft after #738 lands.
