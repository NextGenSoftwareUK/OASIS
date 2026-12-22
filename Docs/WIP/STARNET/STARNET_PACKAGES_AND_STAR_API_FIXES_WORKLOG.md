# STARNET packages and STAR API fixes: work log (batch B25a)

Branch `fix/starnet-packages-and-star-api` (parent, ONODE Core and STAR ODK submodules). Agent: B25a builder.

## Progress: 13/18 items closed (see the table)

| # | Item | State |
|---|---|---|
| 1 | Cloud package object name and upload precondition | Already in the base commit (hash-named, write-once objects); existing tests lock it in |
| 2 | Local package store key | Done: file name comes from the record id and the package hash, written with create-new |
| 3 | Download by id and by name | Done: visibility check on every download path; by-name picks a visible record |
| 4 | Version lists and "latest" | Done: unreadable versions are skipped, latest is a numeric version compare |
| 5 | Uninstall and installed-record loads | Done: only the installer's own record is found or removed |
| 6 | ServerFiles.CanUse | Done: per-request scope; only folders that request made |
| 7 | Names and versions used in file paths | Done: renames and dependency installs use the safe folder name |
| 8 | EditAsync | Already in the base commit (tests exist in STARNETManagerOwnershipTests) |
| 9 | Anonymous list and search filter in the store, paging | NOT DONE (see below) |
| 10 | Anonymous metadata reads without server folders | Done: result filter clears SourcePath and PublishedPath for non-authors |
| 11 | Anonymous GraphQL cosmic queries | Done: signed-in callers read as themselves; anonymous reads stay allowed, as REST allows them. No automated test |
| 12 | GraphQL update mutations and createGeoHotSpot | Done: load, then change only name and description; same validator as REST |
| 13 | GraphQL stub mutations | Done: they return a NOT_IMPLEMENTED error |
| 14 | GeoHotSpot trigger state, reward ids, CollectGeoNFT | NOT DONE (see below) |
| 15 | Ignite and extinguish | REST now Wizard-only; gRPC already Wizard-only with no default credentials |
| 16 | Public rank and league | Intended, no change |
| 17 | Light server guard, WebUI hub | Light guard done; hub needs sign-in |
| 18 | gRPC holon lists read as the caller | Fixed by STAR ODK de693ff; NOT checked that a test covers it |

## 2026-12-21

- Item 2 trace: a caller-saved DNA id cannot reach `StoreLocalPackage` through `PublishByIdAsync`: update copies only editable fields, and `STARNETDNA`, `MetaData`, `Id` are protected. The local store was still hardened.
- Item 16: `GET /api/competition/rank/{avatarId}/...` and `league/{avatarId}/...` are listed in the Competition section of `Docs/Devs/API Documentation/WEB5_STAR_API_Documentation.md` and return what the public leaderboard already shows. Intended, unchanged.
- Item 9 not done: the provider interface has no paging for `LoadAllHolons`, and a store-level published filter needs a new published metadata key written at publish and unpublish plus a backfill of existing records. That is a data migration and product decision. List routes already use the shallow load (no children).
- Item 14 not done: moving the trigger state out of owner-writable metadata needs a claim holon per hotspot and avatar (new holon type and a migration of existing states), and the rule for which GeoNFTs a player may collect needs a product decision. Open.
- Item 17: the WebUI project is kept for reference and is not built and has no test project, so the hub change (sign-in required) has no automated test.
- Surfaces: REST ignite and extinguish need a Wizard; the five GraphQL stub mutations answer NOT_IMPLEMENTED. No route was added, removed or renamed, so the SDKs, MCP tools and Postman collection keep the same operations.
- Tests: ONODE Core STARNET and ServerFiles tests 183 (181 passed in the full filtered run; the other two, in StarnetServerFilesTests, passed after their fixture was corrected, 14/14). STAR WebAPI unit tests 149/149. STAR unit tests 18/18.
- Not done: the new tests were not run against the old code, so no red run is recorded. GraphQL update, stub and createGeoHotSpot changes (items 12, 13) have no new tests.
- Before pushing: move the pins in `Docker/oasis-dependency-versions.env` with the submodule gitlinks (`Scripts/sync_railway_dependency_manifest.py`).

## 2026-12-22 - round 2 follow-up (Sonnet session)

- Item 18 (STAR ODK `de693ff`, holon lists read as the caller): no test covered it. Added `StarHolonListsReadAsCallerTests` (STAR WebAPI unit tests): it reads every `HolonManager.Instance` list call (by type, parent or metadata) in the STAR controllers and gRPC services and fails when one leaves out `avatarId:` or `includePublic: true`. Run against the sources before `de693ff` it finds all three Holons controller calls without the avatar (red); on the branch 2/2 pass.
- Item 9 (store-level filter and paging for anonymous STARNET list and search) and item 14 (GeoHotSpot trigger state, reward GeoNFT ids, `CollectGeoNFTAsync`) are not done: item 9 needs a paging method on the storage provider interface (every provider), a published metadata key and a backfill of existing records; item 14 needs a claim-holon design (one expiring claim per avatar and hot spot, written atomically) and a migration of stored trigger state. Each changes shared Core and provider contracts, so they are separate pieces of work, not part of this branch.
