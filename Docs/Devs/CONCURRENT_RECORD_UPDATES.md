# Concurrent updates of manager-owned records

Karma, leaderboard scores, settings, GeoNFT collection counts and the HerzID counter are read, changed and written back.
`HolonManager.UpdateRecordAsync` (settings: `UpdateSettingsRecordAsync`) is the one place that decides how that is
protected. It decides up front from what the write provider implements; it never tries one way and falls back.

| Write provider | How it is written | Guarantee |
|---|---|---|
| Implements `IConditionalHolonStorageProvider`: MongoDB, SQLite, Neo4j, PostgreSQL, PgVector, SQL Server, Oracle, DynamoDB, Google Cloud, Supabase | Revision-checked write, up to 8 attempts, then an error | No update is lost, across processes and instances |
| Any other provider | **Refused** by default with `UPDATE_REQUIRES_REVISION_CHECKS`; nothing is written. A caller that opts in (`allowUnguardedSave`) loads fresh, applies and saves once, under a per-record lock in the process | Refused: nothing to lose. Opted in: safe within one instance; two instances at the same moment may lose an update, and the result carries the warning |

## Who may opt in

Only values where the last write winning is acceptable. Money, claim, limit, ownership, plan, role, permission, consent and key records never opt in.

| Records | Opts in |
|---|---|
| Karma record and its history pages | Yes, with the warning. Separate summed entries are the proper later fix. |
| Plain settings: chat, gifts, social, video, messaging statistics, leaderboard per-avatar statistics, game audio and input preferences, omniverse preferences | Yes, with the warning |
| Subscription, eggs, leagues and tournaments (`SaveProtectedSettingAsync`) | No |
| Competition locks and leaderboard scores, GeoNFT collection records, HerzID counter, and every other caller | No |

A new manager that needs read-modify-write calls the helper. A provider gains the stronger guarantee by implementing
`IConditionalHolonStorageProvider`; no manager changes.

Not covered: avatar and avatar detail saves (the karma audit and GeoNFT inventory written there) have no revision check.
