# Our World quest and GeoNFT test fixtures

Run `Scripts/seed_our_world_quest_test_matrix.ps1` to create a stable development dataset beside the Anorak quest. The script uses the normal WEB4 mint/place APIs and WEB5 quest API. It stores IDs in `%LOCALAPPDATA%/OASIS/our-world-quest-test-matrix.json`, so interrupted and repeated runs reuse the same records.

To seed or reconcile every Our World GeoNFT, GeoHotSpot and quest fixture—including
the original Anorak startup quest and separate park talking-tree quests—in the required dependency order, run:

```powershell
./Scripts/seed_our_world_all.ps1
```

Preview without changing API data:

```powershell
./Scripts/seed_our_world_quest_test_matrix.ps1 -PlanOnly
```

Seed or reconcile the development fixtures:

```powershell
./Scripts/seed_our_world_quest_test_matrix.ps1
```

Seed the complete GeoHotSpot trigger/reward/policy matrix after the GeoNFT
fixtures exist:

```powershell
./Scripts/seed_our_world_geohotspot_quest_matrix.ps1
```

This seeder is resumable: it verifies IDs saved in
`%LOCALAPPDATA%/OASIS/our-world-geohotspot-quest-matrix.json` and continues from
the first missing fixture. A `SUBSCRIPTION_AUTHORITY_UNAVAILABLE` response is a
WEB4 deployment failure, not an entitlement signal. Verify
`POST /api/subscription/authorize-request` on development WEB4 and deploy the
Mongo usage-aggregate mapping fix described in
[WEB4_SUBSCRIPTION_AUTHORITY.md](../../Devs/WEB4_SUBSCRIPTION_AUTHORITY.md) before rerunning.
The development WEB5 deployment must also set
`WEB4_API_BASE_URL=https://dev.api.web4.oasisomniverse.one`; otherwise WEB5 uses
the production default and rejects the development avatar token as an authority
failure.
WEB4 authority failure, not an entitlement signal. Verify the complete
authorize/start/settle protocol on an isolated development subscriber using
the [usage runbook](../Subscriptions/WEB4_SUBSCRIPTION_USAGE_OPERATIONS.md), and check the
single-ID Mongo persistence mapping described in
[WEB4_SUBSCRIPTION_AUTHORITY.md](../../Devs/WEB4_SUBSCRIPTION_AUTHORITY.md) before rerunning.
The retired authorize-request endpoint returns 410. Seed clients must support
stable Idempotency-Key values before using the new consuming-service protocol.
The development WEB5 deployment must also set
`WEB4_API_BASE_URL=https://dev.api.web4.oasisomniverse.one`. Old WEB5 builds could
use a production default and reject the development avatar token as an authority
failure; the new SDK requires this URL explicitly.

Before a fresh manual pass, preview and then apply the scoped reset:

```powershell
./Scripts/reset_our_world_test_progress.ps1
./Scripts/reset_our_world_test_progress.ps1 -Apply
```

It removes tagged test inventory and collection history, resets matching quest
progress, clears the matrix hotspots' trigger journals, preserves unrelated
inventory, and verifies the resulting zero-progress state.

## Quest modes

| Quest | Mode | Expected portal behavior |
| --- | --- | --- |
| Chromatic Canopy: Any Path | `AnyOrder` | All three eligible portals appear; collecting any one completes only its matching objective. |
| Celestial Garden: Follow the Sequence | `InOrder` | Only the current objective portal appears; the next becomes active after the current one completes. |
| Renewal Cycle: Living Echoes | `AnyOrder` | Three repeatable/cooldown portals may appear together; each objective progresses independently. |
| Custodians of Scarcity | `InOrder` | Global precedence, globally unlimited and exclusive fixtures activate sequentially. |

Each GeoNFT quest's live description expands that summary into its exact test
contract:

| Quest | Exact rules called out in its description |
| --- | --- |
| Chromatic Canopy: Any Path | All portals visible; independent objective completion; all three fixtures non-permanent/shareable, no global cap, one collection per player, and no cooldown; objective and final quest animations. |
| Celestial Garden: Follow the Sequence | Current portal only; Moonlit Reed permanent with 30-second cooldown; Prism Bloom exclusive with two collections; Verdant Starfruit global quantity 5 overriding player quantity 1; completion animations. |
| Renewal Cycle: Living Echoes | All portals visible; Solar Lotus immediate permanent respawn; Tideglass Moss permanent 20-second respawn; Echo Seed unlimited per-player supply with 10-second cooldown; completion animations. |
| Custodians of Scarcity | Current portal only; Crystal Thistle global 2 overriding player 5; Obsidian Pod global unlimited overriding player zero with 15-second cooldown; Silver Lichen exclusive, two collections, 5-second cooldown; completion animations. |

The seeder reconciles descriptions on existing quests and fails verification if
WEB5 does not return the exact persisted text.

The three GeoHotSpot matrix quests deliberately use verbose in-game descriptions
so a tester can see the precise contract without consulting source code:

| Quest | Exact rules called out in its description |
| --- | --- |
| GeoHotSpot Signals: Four Ways In | In-order visibility; 20 m arrival; 8-second dwell with permanent spawn and 20-second cooldown; 5-second AR gaze with unsafe-zone placement; AR touch with quantity 2 and unsafe-zone placement. |
| GeoHotSpot Rewards: Purple Protocol | Any-order visibility/independent progress; the exact inventory or GeoNFT reward for every objective; global, player, sharing, and cooldown limits; and all nine cross-game event types assigned across the objectives. |
| GeoHotSpot Limits: Shared Ground | Any-order visibility/independent progress; finite-global-over-player precedence; unlimited per-player quantity; exclusive near-player unsafe-zone placement; and permanent/shareable near-player dwell with cooldown. |

The seeder updates existing quests as well as creating missing ones and verifies
that WEB5 persisted each exact description. This keeps the live labels synchronized
with the executable fixture contract.

## GeoNFT rules and display metadata

| Item | Rarity | Permanent | Shared | Global | Per player | Cooldown | Purpose |
| --- | --- | ---: | ---: | ---: | ---: | ---: | --- |
| Aurora Fern | Uncommon | No | Yes | 0 | 1 | 0 | Once per avatar; alphabetic/search fixture |
| Cobalt Mushroom | Rare | No | Yes | 0 | 1 | 0 | Description and rarity fixture |
| Ember Orchid | Epic | No | Yes | 0 | 1 | 0 | Any-order final authored row |
| Moonlit Reed | Common | Yes | Yes | 0 | 1 | 30 s | Unlimited permanent spawn with cooldown |
| Prism Bloom | Legendary | No | No | 0 | 2 | 0 | Exclusive claim and finite per-player quantity |
| Verdant Starfruit | Mythic | No | Yes | 5 | 1 | 0 | Global limit overrides per-player value |
| Solar Lotus | Celestial | Yes | Yes | 0 | 1 | 0 | Permanent, unlimited, immediate respawn |
| Tideglass Moss | Uncommon | Yes | Yes | 0 | 1 | 20 s | Permanent, unlimited, timed respawn |
| Echo Seed | Rare | No | Yes | 0 | -1 | 10 s | Unlimited per-avatar supply with cooldown |
| Crystal Thistle | Epic | No | Yes | 2 | 5 | 0 | Finite global limit overrides player limit |
| Obsidian Pod | Legendary | No | Yes | -1 | 0 | 15 s | Unlimited global value overrides zero player limit |
| Silver Lichen | Mythic | No | No | 0 | 2 | 5 s | Exclusive claim with two collections for the claimant |
| Dormant Bulb | Dormant | No | Yes | 0 | 0 | 0 | Intentionally ineligible; portal must remain hidden |
| Exhausted Cone | Exhausted | No | No | 0 | 0 | 60 s | Intentionally ineligible exclusive fixture |

The unique names, descriptions, images and rarity metadata are intentional. Use them to verify inventory live search, name/source/rarity ordering, identity filtering, image loading and selected-row highlighting. Use the four quest titles and descriptions to verify quest search and selected-row highlighting.

## Coverage boundaries

The hosted records cover every behaviorally distinct rule class: permanent unlimited
with zero/nonzero cooldown, per-avatar zero/finite/unlimited limits, global
finite/unlimited precedence, shared and exclusive placement claims, and both quest
objective ordering modes. The automated 1,536-case Cartesian policy suite remains
the exhaustive verification for redundant numeric combinations and boundary times.
The two zero-limit fixtures are intentionally excluded from quests because including
an ineligible objective would make that quest impossible to complete.

The full local runner last passed on 2026-09-22 with seven executed stages and
no failures: WEB5 Release build, focused GeoHotSpot contracts, the 1,536-case
policy matrix, SQLite persistence, Unity EditMode runtime behavior, two-avatar /
two-replica concurrency, and interruption/replay recovery. Configured live
MongoDB/Neo4j profiles and physical-device acceptance remain explicit external
stages and must not be inferred from the local result.

This suite does not edit or reset Anorak. Collection history is persistent, so use isolated avatars when testing multiplayer and global/exclusive limits. The complete policy and manual acceptance matrix remains in [GEONFT_COLLECTION_TEST_MATRIX.md](../../Devs/GEONFT_COLLECTION_TEST_MATRIX.md).
