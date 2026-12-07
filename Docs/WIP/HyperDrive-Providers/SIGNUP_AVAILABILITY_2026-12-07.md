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
