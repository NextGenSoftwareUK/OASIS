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
| 9 | Anonymous list and search filter in the store, paging | Store filter done (key `StarnetPublished`, backfill script); paging NOT done (see 2026-12-22 entry) |
| 10 | Anonymous metadata reads without server folders | Done: result filter clears SourcePath and PublishedPath for non-authors |
| 11 | Anonymous GraphQL cosmic queries | Done: signed-in callers read as themselves; anonymous reads stay allowed, as REST allows them. No automated test |
| 12 | GraphQL update mutations and createGeoHotSpot | Done: load, then change only name and description; same validator as REST |
| 13 | GraphQL stub mutations | Done: they return a NOT_IMPLEMENTED error |
| 14 | GeoHotSpot trigger state, reward ids, CollectGeoNFT | Trigger state moved to a reserved record per hotspot; CollectGeoNFT now needs the caller position and refuses outside 50 m (see 2026-12-22 entry) |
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

## 2026-12-22 - items 9 and 14 (Atlas (Claude))

Item 9 (anonymous STARNET list and search):
- Every save of a STARNET record's DNA now writes the metadata key `StarnetPublished` ("1" when `PublishedOnSTARNET`, else "0"): in `STARNETHolon.STARNETDNA` (Core) and `STARNETManagerBase.StampPublished` (the update paths). The anonymous `LoadAllAsync`/`LoadAll` ask the store for records with that key (`LoadHolonsByMetaData`) instead of loading every record; the in-memory visibility filter still runs after, so it stays the rule of record.
- Backfill for records saved before: `Scripts/Migrations/backfill_starnet_published.py` (dry run by default, `--apply` writes, idempotent, ids kept, through the Data API). NOT run anywhere; ACTIONS-FOR-DAVID entry STARNET-PUBLISHED-BACKFILL-2026-12-22. Until it runs, old published records are missing from the anonymous list.
- Anonymous `Search` still searches then filters (the search path takes a free-text term the metadata query cannot express); paging is NOT done: the provider interface has no paging for these loads, so only the amount loaded shrinks (published records only), not the page size. Open.
- Tests: `STARNETPublishedKeyTests` (3 cases); ONODE Core unit tests with the STARNET filter 184/184 passed. The new store query itself needs a real store (CI).

Item 14 (GeoHotSpot trigger state):
- The counters and receipts (`GlobalCount`, per-avatar counts, accepted and pending operations) moved from the hotspot's own metadata (owner-writable) into one reserved system record per hotspot (entity `geoHotSpotTriggerState`, id fixed by the hotspot id, reserved in Core `SystemHolonWrites`). The reservation is one revision-checked write (`UpdateSystemRecordAsync`): eligibility is checked on the stored counters and the pending receipt written in the same step, so two callers or two API instances can no longer both take the last spot; the in-process lock stays as a cheap guard. `GetEligibility` now takes the stored state; the STAR `GET geohotspots/eligible` loads it per hotspot.
- Counters stored in the old place are not copied (they were owner-editable, so not trusted): limited-quantity hotspots can be triggered up to their limit again once. Recorded for David as GEOHOTSPOT-STATE-2026-12-22 with the reset as the default.
- Tests: `GeoHotSpotTriggerStateTests` (3 cases), STAR `GeoHotSpotsControllerTests` updated; ONODE Core 188/188 passed with the GeoHotSpot and STARNET filters. The revision-checked write itself needs a real store (CI).
- NOT done: the radius check and once-per-avatar rule on the direct collect route (`CollectGeoNFTAsync`, which keeps its history in the avatar's own metadata). The collect request carries no location, so a radius check needs a new request field on every API surface (REST, gRPC, GraphQL, SDKs, MCP, Postman, docs) and a decision on where the location comes from. Open, needs the Tech Lead's decision.

## 2026-12-22 - CollectGeoNFT location (Atlas (Claude), Tech Lead decision)

- `CollectGeoNFTRequest` and the hosted-sync `HyperDriveGeoNftCollectionCommand` gained `Latitude` and `Longitude`. `GeoNFTCollectionPolicy.CheckCollectLocation` refuses a missing or impossible position and one more than `CollectRadiusMetres` (50 m) from the placement (`GEONFT_COLLECT_LOCATION_REFUSED`). `NFTManager.CollectGeoNFTAsync` enforces it for every caller (REST, gRPC, GraphQL pass the same request); the GeoHotSpot trigger passes `locationVerified: true` because it checks its own evidence and radius, and that flag is a code parameter, never read from a request. The hosted-sync executor checks the command's position the same way.
- Once per avatar: the existing per-placement limits (`PlayerSpawnQuantity`, cooldown, global quantity) in `CollectGeoNFTInventoryAsync` still decide; unchanged. Their history is kept in the avatar's own metadata; whether an avatar can edit that through the avatar-detail update route is NOT checked and stays open.
- Surfaces: REST model, gRPC and GraphQL (JSON passthrough, nothing to regenerate; `generate_rest_transport.py` produced no change), hosted-sync command, Postman example body (`generate_web4_full_postman.py`), OASIS API release history. Not updated: the npm SDKs and the WEB6 MCP catalogue (not in this checkout; the MCP route list carries no request fields), OASISDocsWebsite and the Our World client (they send no position yet, so their collect calls will be refused until they do).
- Tests: `GeoNFTCollectLocationTests` (11 cases) plus the existing GeoNFT, collection-affinity and idempotency tests, 38/38 passed in Core unit tests.
- Anonymous STARNET paging: recorded as a follow-up for Atlas (provider paging belongs to provider completeness), not built (Tech Lead, 2026-12-22). Counter reset accepted (Tech Lead).
