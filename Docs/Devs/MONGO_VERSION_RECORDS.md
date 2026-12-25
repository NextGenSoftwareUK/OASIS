# MongoDBOASIS revision history: version records

Owner: Atlas (Claude). Applies to the Holon, Avatar and AvatarDetail families of the MongoDBOASIS provider.

## Why

Older builds copied the full previous document into an archive embedded in the same document (`OasisHolonRevisionArchive`) on every save of an existing record and never pruned it. A frequently saved record therefore grew by one full snapshot per save and would reach MongoDB's 16 MB document limit, after which every save of that record fails.

## Layout now

- History lives in a sibling collection of the SAME database, named `<family>_versions` (`Holon_versions`, `Avatar_versions`, `AvatarDetail_versions`). No new database and no new connection string (OASIS keeps exactly three databases).
- One document per archived revision:

| Field | Meaning |
|---|---|
| `_id` | `"<native _id of the record>:<SHA-256 (upper hex) of the snapshot BSON>"` |
| `Key` | the record's native `_id` |
| `Version` | logical version of the snapshot |
| `sha256` | the same digest (checked on every read) |
| `bson` | the exact archived snapshot, byte for byte |

- Index on `(Key, Version)`, created on first use.
- Forward-only and identity checks are unchanged: a replacement may not change the public identity or move the logical version backwards; archived revisions never exceed the current one.

## Write order

1. `MongoNativeHolonHistory.Stage` validates the observed record and its existing history, carries any legacy embedded archive forward UNCHANGED (never extended), and attaches the pending version record to the replacement under the top-level field `$oasisPendingVersion`. MongoDB rejects a top-level `$` field, so a writer that forgets to flush fails loudly instead of silently losing history.
2. The writer calls `MongoHolonVersionStore.Flush/FlushAsync` (or `FlushEntriesAsync` for the import transaction), which upserts the version record by `_id` (idempotent) and removes the pending field.
3. Only then does the record's own compare-and-set replace run (same session/transaction where the caller has one).

A lost compare-and-set, or a crash between 2 and 3, leaves at most a duplicate of a still-current revision (same `_id` for the same observed revision, so two writers that observed one revision share one record). Readers tolerate it: equal payloads for one logical version are collapsed; different payloads are still reported as an ambiguity.

## Readers

Every reader loads the version records of the records it reads and passes them to `MongoNativeHolonHistory.Read(document, versions: ...)`: single and collection holon reads at a version, history export, avatar/detail history reads (the alias search also looks for earlier names in the versions collection), search by version, CQL historical window, seal-chain verification. An entry that exists both embedded and as a version record (mid-migration) is read once.

## Lifecycle

- Retention (X08 prune) removes the selected version records (and legacy embedded entries) with the same checks.
- Purge, bulk-import hard delete and avatar permanent deletion remove the record's version records with it.

## Per-record opt-out (seam)

`MongoNativeHolonHistory.Stage(..., retainHistory: false)` writes no version record and carries an existing archive forward. It is the seam for the `oasis_revision_history=current-only` metadata the three-databases work adds in Core (`HolonRevisionHistory`, ledger kinds only); that Core type is not on Development yet, so no writer passes `false` today. When that work merges, the writers pass `retainHistory: !HolonRevisionHistory.IsCurrentOnly(metadata)`.

## Migration of existing embedded archives

`Scripts/MongoHistory/migrate_embedded_archives_to_versions.py` (dry run by default; `--apply` writes). Needs `pymongo` and the connection string in the environment variable `OASIS_MONGO_MIGRATION_URI`. Per record: upsert the version records, then remove the embedded field with a compare-and-set on the exact archive value read; a record that changed meanwhile is skipped and reported (re-run). Legacy `json` entries (no BSON types to preserve) are left embedded. It must not be run on a shared or production database without David's explicit yes.

Offline checks of the planning logic: `python -m unittest discover -s Scripts/MongoHistory -p "test_*.py"`.

## Tests

- Unit: `MongoNativeHolonHistoryTests`, `MongoNativeAccountHistoryTests`, `MongoHistoricalSearchTests` (bounded document after 2000 staged saves, tamper checks, idempotent ids, legacy carry-forward, opt-out seam).
- Real MongoDB (CI): `MongoVersionRecordsIntegrationTests` (400 saves keep the document bounded and every version readable; a legacy embedded archive still reads and a new save does not grow it).

## Reads and the old embedded archive
Every read that does not ask for a version excludes `OasisHolonRevisionArchive` on the server (`MongoRevisionArchiveProjection`),
including joined and unioned records, so existing documents cost nothing extra before they are migrated.

## Retention (OASIS DNA)
`OASIS.StorageProviders.MongoDBOASIS.RevisionHistoryVersionsToKeep` (default `0`): how many earlier versions of each record are
kept in `<family>_versions`. `0` keeps every version and deletes nothing. A value above 0 deletes older version records as new
ones are written; sealed records always keep all versions. It does not trim archives still embedded in older documents.

## Current-version-only holons
A holon whose metadata has `oasis_revision_history=current-only` (Core `HolonRevisionHistory`) gets no new version record.
History it already has is kept. Normal holons keep every version.
