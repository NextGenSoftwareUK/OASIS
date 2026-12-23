# Concurrent updates of manager-owned records

Karma, leaderboard scores, settings, GeoNFT collection counts and the HerzID counter are read, changed and written back.
`HolonManager.UpdateRecordAsync` (settings: `UpdateSettingsRecordAsync`) is the one place that decides how that is
protected. It decides up front from what the write provider implements; it never tries one way and falls back.

| Write provider | How it is written | Guarantee |
|---|---|---|
| Implements `IConditionalHolonStorageProvider`: MongoDB, SQLite, Neo4j, PostgreSQL, PgVector, SQL Server, Oracle, DynamoDB, Google Cloud, Supabase | Revision-checked write, up to 8 attempts, then an error | No update is lost, across processes and instances |
| Any other provider | Load fresh, apply, save once, under a per-record lock in the process | Safe within one instance. Two instances at the same moment may lose an update; the result carries warning `UPDATE_NOT_CONCURRENCY_SAFE` in its message and in `MetaData["warningCode"]` |

A new manager that needs read-modify-write calls the helper. A provider gains the stronger guarantee by implementing
`IConditionalHolonStorageProvider`; no manager changes.

Not covered: avatar and avatar detail saves (the karma audit and GeoNFT inventory written there) have no revision check.
