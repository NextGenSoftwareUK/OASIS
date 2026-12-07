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
