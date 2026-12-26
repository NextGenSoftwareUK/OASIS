# Stale avatar saves: work log

Design: `OASISDocs/Security/Audit-2026-12-08-v3/briefs/b20b-stale-avatar-save-design.md` (FB-RST-14, FB-RST-16, FB-W4M-13, FB-BIL-11).

## Progress

| Item | State |
|---|---|
| Core `UpdateAvatarAsync(id, change, attempts)`: fresh load, change, save declaring the revision, reload and retry on a refused save | Done (6 unit tests) |
| `AVATAR_SAVE_CONFLICT` error code and message; the store's refusal is never failed over | Done |
| Core `UpdateAvatarProfileFieldsAsync(id, fields)` (Title, FirstName, LastName, AvatarType only) | Done |
| REST update by id, email, username; GraphQL `updateAvatar`; `update-settings`; admin verify; BeamOut; the two settings saves in `SettingsManager` moved onto the helper | Done |
| SQLite integration test: a save from an older revision is refused and the newer account is kept | Done |
| Refusing every stale save for all 42 save paths (the Legacy save declares its successor everywhere) | Open: see below |
| Mongo integration test in CI | Open (CI only, never the shared Atlas cluster) |

## 22 December 2026 (Sonnet 5.5 builder)

- A change made through `UpdateAvatarAsync` loads the account fresh, applies the change, and saves it declaring the revision it
  loaded (`PrepareAccountVersionForSaving`). Mongo, SQLite and Neo4j refuse the save when the stored account has moved on
  (`OASIS_LIFECYCLE_CONFLICT`); the manager maps that to `AVATAR_SAVE_CONFLICT`, does not try another provider, and the helper
  reloads and applies the change again, up to 3 times.
- Because the change is applied to a fresh copy, a profile form, settings form or held session built from an older view can no longer
  write an old password hash, session, key or setting back over a newer one.
- `BeamOutAsync` and `BeamOut` now write only the beam-out time, on a fresh copy.
- The rig used by the password reset tests now stores a created date and version, and refuses a declared stale save like Mongo, SQLite
  and Neo4j do; full Core.UnitTests 6104 passed (5 skipped, not from this work); WEB4 WebAPI unit tests 1713 passed.
- Surfaces: no route, operation or tool changed its shape, so no SDK, MCP tool, Postman or GraphQL schema change was needed. An update
  can now answer `AVATAR_SAVE_CONFLICT` after three lost races; `Docs/Devs/API Documentation/WEB4 OASIS API/Avatar-API.md` says so.

### Still open (not done in this batch)

- Legacy saves from the other paths do not declare a revision, so they remain last-writer-wins: Auth (refresh, revoke), session revocation,
  Access, the reset verify and issue saves, KeyManager `SaveLinkedWallets`, WalletManager `HyperDriveSave`, WEB6 `KeyVaultManager`, GeoHotSpot,
  QuestRewardGrantService, Sandbox, the MCP `web4_avatar_save` and the dead `RetryAvatarSaveInBackgroundAsync`. Turning the declaration on
  for every save needs each of these moved onto `UpdateAvatarAsync` first, or a stale held copy would be refused at login.
- Close the `Guid.Empty` route around `AccountSaveRevision.RequireDeclaredSuccessor` after checking how V2 replication relies on it.
- Stores other than Mongo, SQLite and Neo4j do not compare revisions: last writer wins there (they stay documented as such).
