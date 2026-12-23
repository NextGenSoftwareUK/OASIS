# Sign-up availability checks (Warp (Claude), 7 December 2026)

**Do not merge until the Tech Lead has been told: this changes sign-up for everyone.**

## Rule
An email or username is free only when the current provider and every auto-failover provider answer and find nothing.
An avatar from any of them means "in use". Any error, timeout or unavailable provider stops sign-up or the change with
"We could not check whether this email (or username) is available. Please try again." and creates nothing. The message
is the same whether or not the address is registered.

Covered paths: sign-up (REST, GraphQL, gRPC, sandbox and boot all go through `RegisterAsync`), email or username changes
(`AvatarManager` update and `AvatarProfileController`, which answers 503). `OidcController` creates no avatars.

## Provider contract
`CoreStorageConformance` now requires a missing username and email to come back as absent (success with no record, or
`RecordNotFound`). Passed so far: SQLite (real engine). Every other provider is **not yet run**.

## Before merging
- Every provider that serves avatar lookups in dev, staging or production passes the contract in CI.
- A failover provider that is down now blocks sign-up. Check each environment's failover list holds only providers that
  are really running.

## Not covered
- Two sign-ups at the same moment can both pass. Neither MongoDB (unique index on `HolonId` only) nor SQLite has a unique
  constraint on normalised email or username. No index was added and the shared Atlas database was not queried; both need
  David.

## Correction: which providers the check asks (Warp (Claude), 7 December 2026)

The first version asked every provider on the general failover list. The shipped DNA lists 13 there, several of which a
node does not run, so every sign-up would have been refused. The check now asks the current provider and the DNA's own
`AutoFailOverProvidersForCheckIfEmailAlreadyInUse` / `...UsernameAlreadyInUse` lists (`MongoDBOASIS` in the repository
copies). The live Railway DNA has not been read from here, so confirm those two keys before merging.

Remaining limit: if avatar writes can fail over to a provider that is not on these lists, an account written there during
an outage is not seen by the check. Add such providers to both lists.

## Whole sign-up test and a password exposure (Warp (Claude), 7 December 2026)

`SignUpCreatesNothingWhenALookupCannotAnswer` runs `RegisterAsync` with either lookup failing or timing out: nothing is
saved. It found that a username refusal (taken or unknown, including before this change) returned the half-built avatar,
whose password was not yet hashed. `Result` is now null. Whether any API response serialised that password has not been
checked.

## The switch (7 December 2026)

The strict rule above is behind `OASIS.Security.StrictAvatarAvailabilityCheck`, **false by default** in the C# class and
in every DNA copy. Off, the checks behave as before: current provider only, and a failed lookup counts as free. Nothing
changes in Railway until the key is added to `OASIS_DNA_JSON`; absent means false.

Turn on with `OASIS.Security.StrictAvatarAvailabilityCheck: true`, only after every provider named in
`AutoFailOverProvidersForCheckIf...AlreadyInUse` passes the missing-avatar contract on a real engine.

## Simultaneous sign-ups: the name claim (7 December 2026, Warp (Claude))

`OASIS.Security.UniqueAvatarNames` (false by default). On, MongoDB and SQLite claim the username and email in the same
transaction as the avatar write. Two names are the same when trimmed, put in Unicode form C and lower-cased
(invariant): one function, `AvatarNameClaim.Normalize`, used by the save and the availability check. The loser gets
"already in use" (`AVATAR_NAME_TAKEN`) and no avatar. Messages and logs never contain the name.

- **Failover:** a save that creates an account or changes a username or email is written only to the current provider.
  If that fails the caller gets "try again shortly" (`AVATAR_SAVE_UNAVAILABLE`). Saves that keep their names fail over
  as before. The test for "keeps its names" reads the avatar (from a replica if need be), so a stale replica can let
  one name-restoring save through during an outage. Cost: one read by id per avatar save.
- **Older accounts** have no claim. A new claim also checks existing avatars, case-insensitively, in the same
  transaction, through an index. MongoDB's two indexes are not created by OASIS. Without them (or without a replica
  set) new accounts and username or email changes fail with `AVATAR_NAME_STORE_MISCONFIGURED`, the problem is logged
  as an error at startup, and saves that keep their names (sign-in, karma, inventory) work as before. SQLite creates
  its own indexes; it folds ASCII only.
  Stored values with surrounding spaces or another Unicode form are not matched until backfilled.
- **Ordinary saves** by accounts that already share a name work. A rename takes the new claim and frees its own old one.
- **Replication** writes are applied even when the name is claimed by another avatar; the clash is recorded in
  `AvatarNameConflict` (avatar ids and kind only) and logged as a warning. Avatar replication to these two providers is
  a single attempt, not a queue, so nothing is retried or blocked. SQLite's older exact-match unique indexes still
  refuse an identical spelling, which shows as a replication warning, as before.
- **Deletion:** permanent delete removes the claim; soft delete keeps it. **Export:** the data export contains holons,
  not the account record; claims hold nothing beyond the account's own username and email.
- **Part-way failure:** if the avatar detail cannot be saved, sign-up removes the avatar again, freeing the name.
- No guarantee on other providers.

### Finding and resolving a replication clash

A record in `AvatarNameConflict` holds `AvatarId` (the replicated avatar), `Kind` (`username` or `email`),
`HeldByAvatarId` (who holds the claim on that replica) and `DetectedUtc`. It holds no name, password or token. The same
event is logged as a warning.

1. List them: `db.AvatarNameConflict.find()` (MongoDB) or `SELECT * FROM AvatarNameConflict;` (SQLite).
2. Load both avatars by id on the primary (the write authority) and see which should keep the name.
3. Rename the other one through the normal avatar update, which takes its new claim and replicates.
4. If the claim on the replica belongs to the wrong avatar (the primary shows no clash), delete that one
   `AvatarNameClaim` entry there and save the right avatar again.
5. Delete the conflict record.

### Rollout on the shared Atlas cluster (each step needs David's approval; nothing has been run there)

1. Read-only, bounded report of names that collide once lower-cased: one aggregation on `Avatar` projecting
   `toLower(Username)`, grouped, `count > 1`, `maxTimeMS` 5000, limit 100; the same for `Email`. Run once, off peak.
2. David decides what happens to any collisions.
3. Create two non-unique indexes on `Avatar`: `{Username: 1}` and `{Email: 1}`, collation `{locale: "en", strength: 2}`.
   Without them the check would scan the whole collection on every sign-up. The build reads each avatar once.
4. Turn the switch on in development, then staging, then production (`OASIS_DNA_JSON`).
5. Backfill older accounts: one claim per account in small paced batches, skipping names that collide.

### Work log: 7 December 2026 (Warp (Claude))

- 574 first merged into the 566 branch (`work/warp-signup`), not Development, so Development's Core pin (`8d796f7c23`) used
  `UniqueAvatarNames` and `AvatarNameTaken` before the parent change existed and the WEB4 build was red.
- Fixed by merging Development into `work/warp-signup` (head `0638700f24`), taking Development's gitlinks (Core `8d796f7c23`,
  STAR `ae475193b3`) and syncing the pins. WEB4 build 0 errors; Core unit 5794 passed, 4 skipped; SQLite unit 230/230.
  Merged to Development as `42df8d5998`.
- Core PR 33 turned out to be empty after rebase (already in Core 34); closed as covered.
- Lesson: check each PR's base branch before reporting it ready.
- Open: Atlas steps above (David approval), a CI run on the merged head.

### Rollout step 1 result: 8 December 2026 (Warp (Claude), David approved the report only)

- Ran the bounded read-only report (one aggregation per field, maxTimeMS 5000, limit 100, one run) against `Avatar` in the
  dev database (OASISAPI_DEV) on the shared cluster, using the connection from the dev WEB4 `OASIS_DNA_JSON`.
- Email: 0 names that collide once lower-cased. Username: 1 group, 5 avatars sharing one lower-cased name (starts "oas").
- David decides what happens to that group before steps 2 to 5 (indexes, switch, backfill). Staging and production not read.
- Nothing was written. Credentials stayed out of files and chat; the temporary copy was deleted.

### Rollout step 2 decision: 13 December 2026 (Warp (Claude), relayed by the Tech Lead from David)

- David's decision on the collision group (his words, 13 Dec): "yes its fine dont touch the 5".
- The 5 dev avatars sharing one lower-cased username (starts "oas") stay exactly as they are. Nothing is renamed or merged.
- The backfill (step 5) must skip those 5 and any other colliding name.
- Steps 3 to 5 on dev write to the shared Atlas cluster (two indexes, the dev DNA switch, the paced backfill). They need David's own
  yes in the session that runs them, with the exact operations named. Not started.

### Name claims removed: 20 December 2026 (Warp (Claude), David's decision)

- David decided against the claim holons: "just check the avatar name is in use or not, first come first serve" (an avatar stored
  twice is wasteful). `OASIS.Security.UniqueAvatarNames`, the `AvatarNameClaim` code in Core, MongoDB and SQLite, the claim tests,
  the claim phase of the sign-up Mongo script and the error codes `AvatarNameTaken` and `AvatarNameStoreMisconfigured` are removed
  from every copy. `StrictAvatarAvailabilityCheck` (default false) stays. The history is in git: the Core commits `3483545` and
  `c36dc35`, and OASIS `7239592705`, `8687771744` and `81a1e13401`; reverting the removal brings the feature back.
- Atlas steps 2 to 5 are cancelled. Nothing further is needed on Atlas. Railway `OASIS_DNA_JSON` was not read for this key: if it is set there it is now ignored; remove it at the next DNA edit.
