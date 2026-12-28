# Track 9 (WEB4 sandbox) handover - Sandy (Claude), 28 December 2026

Detail: `Docs/WIP/COSMIC ORM/GPT_SANDBOX_TRACK_9_LEDGER.md`.

## State
- PRs: OASIS#683 + Core#102, WEB6#85 (branch `work/track9-claude`), Web4Site#5 (`work/track9-e2e`, cf474a7, worktree `C:\Source\Web4Site\.claude\worktrees\sandy-e2e`). Web4Site merges last (publishes the site).
- Run 52327095167: all 9 combinations failed. Desktop: Failover (save-while-offline step lost the saved ID; balanced reads failed because of it), ordinary save while offline, Import. The last two need Neo4j to receive ordinary saves.
- Fixed in cf474a7: the saved holon ID stays on screen when copies are still arriving. Check run 52380258445 (Chromium desktop only, api_source = cb8643bd54).

## Next
1. Read run 52380258445. If the queued copy still does not arrive, correct the Failover note on the page.
2. Import and ordinary save: wait for Warp's copy fix on Development. Warp, 28 December: written, not compiled, no PR or date; needs reviewer point PF-1, a rebase after 842 and a test run. Timing is the Tech Lead's call.
3. After PR 842 merges (open and conflicting on 28 December): merge Development into `work/track9-claude` and submodules (338 commits behind), rebuild the API image, run again with its SHA.
4. Merge order: #844 with Core#94; #683 with Core#102, WEB6#85, then Web4Site#5.
5. Later: layout, three sizes, Firefox/WebKit, baselines, gallery, UI_GALLERIES.md row. Then remove the Web4Site worktree.

## Later on 28 December
- Run 52380258445 (desktop): the save-while-offline step passes; Import controls 24/24. Two test faults found (stale holon ID in the copy links; route-copy needs a federation example) and fixed in Web4Site `69bbf36`; run 52397882339 checks them.
- Expected still to fail until the copy fix: Import Your Data and the offline ordinary save.
- Own controls still unpressed: two Failover summaries, `#ask-preview`.
- Run 52397882339 (site `69bbf36`): Failover & Replication no longer fails. Still failing: CQL Playground (`#cql-route-copy` stays hidden: the note shows the sample-records message, so `choose('SQLLiteDBOASIS','federation')` still selects a samples recipe; pick one whose `recipe.kind` is not `samples`, see `cql-playground.js` prepareRecords), Import and offline ordinary save (wait on the copy fix). Web4Site `4e3ec0f` (summaries) not yet run. `#ask-preview` needs `routing_ask=true` with `ask_web6_source`. Usage limit reached here.
