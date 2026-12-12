# SQLite integration suite work log

## 7 December 2026 - Warp (Claude)

Result: 1856/1856 pass locally on `work/warp-sqlite-suite` (was 109 failures plus one hang, 110/110 fixed).

Product fixes:
- An empty query window on a database that was never created no longer creates the file or fails with "no such table".
- A caller transaction too weak for a serializable snapshot reports `CQL_CONSISTENCY_UNSUPPORTED`, not `CQL_QUERY_FAILED`.
- The concrete-type catalogue check uses `EXISTS` instead of `count()`.
- Downgrades past `AddSessionAuthority` and `AddGeoNFTIdToAvatarInventory` drop the column natively. Before, EF had no
  recorded model to rebuild the table from. This was also the cause of the hanging Gift migration test.

Tests that were out of date:
- Hand-made `Holon` tables lacked the `MetaDataJson` column.
- Duplicate usernames and emails (now unique).
- Children and typed roles expected without `loadChildren: true` (reads are shallow by default since 15 November).
- Replay without the bound source storage identity; lost-reply injection before the avatar save's commit.
- Whole-entity grouping asserted as unsupported although it is implemented.
- `SQLiteScopedGraphReconciliation` removed: a one-off inspection of one failed run's database, by exact file hashes.

Still open: no CI result yet for this branch.
