# STARNET seed work log

## Progress

| Item | Status |
|---|---|
| Seed data (3 runtimes, 24 games, 2 libraries, 3 keys, 2 quests) | done |
| Seed script, idempotent, through WEB5 create and publish | done |
| Unit tests (13) | 13/13 passing locally |
| CI harness: real WEB4 and WEB5 on throwaway Mongo, seed twice | in progress (first run failed on a missing WEB5 usage key; fixed, rerunning) |
| Runbook in Docs/Devs | written on the branch; goes onto Development and master after the dev run |
| Seed run on dev | waiting on David: a sign-in (see ACTIONS-FOR-DAVID) |
| OAPP list fix (loadedCount and version grouping) | in progress on ONODE.Core branch work/starnet-filter-counts |

## 20 December 2026, Tech Lead (Claude)

- Built `Scripts/StarnetSeed` (seed JSON, `starnet_seed.py`, unit tests, harness) and `.github/workflows/starnet-seed.yml` on branch `work/starnet-seed`.
- Dev check: STARNET has 0 games, 0 OAPPs, 0 quests and 2 stray "E2E Test Runtime" entries.
- First CI harness run: WEB4 and WEB5 published, WEB4 started; WEB5 stopped because `SUBSCRIPTION_SERVICE_KEY_WEB5` was not set. Fixed in the harness.
- OAPP list on dev (`loadedCount` 5, empty result): anonymous callers only see entries published on STARNET, so the 5 records are unpublished. Two real defects were found in `FilterResultsForVersion`: the counts described the raw load, not the visible list, and a holon without a STARNET id was grouped with the previous holon and dropped. Fix and tests are on ONODE.Core branch `work/starnet-filter-counts`.
- Found, not yet fixed: `POST /api/games` binds its body to the `IGame` interface, so it cannot work. The seed uses `/api/games/create` instead.
