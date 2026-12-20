# Self avatar profile: revisions and the unversioned state

Endpoints: `GET /api/avatar/profile` and `PATCH /api/avatar/profile` (WEB4, self only).

Every profile read returns two revisions, `avatarRevision` and `detailRevision`, each `{ "version": n, "versionId": "<guid>" }`. A PATCH sends the pair it read; it succeeds only if the stored row still has that pair, checked in the same atomic save, and the save assigns the next version and a new `versionId`.

## Rows saved before revisions existed

A legacy avatar or avatar-detail row (empty `versionId`, or a negative `version`) is in the explicit **unversioned** state, returned as:

```json
{ "version": 0, "versionId": "00000000-0000-0000-0000-000000000000" }
```

- GET returns that pair; it is not an error.
- PATCH with that expected pair succeeds only while the stored row is still unversioned. The save stamps `version` 1 with a new `versionId`, and `previousVersionId` stays empty: the first stamped version is the origin. Nothing is backfilled for earlier edits.
- A second PATCH with the same expectation fails with the normal conflict (`AVATAR_PROFILE_REVISION_CONFLICT`), because the row is now version 1.
- The pair `(0, empty)` is the only unversioned value accepted; any other invalid combination (negative version, empty `versionId` with a non-zero version) is still rejected.
- No read-time write and no bulk migration is involved.

Implemented for MongoDB, Neo4j and SQLite; the contract type is `AvatarProfileRevision` in Core.
