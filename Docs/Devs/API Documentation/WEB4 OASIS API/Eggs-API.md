# Eggs API

The WEB4 route is `/api/eggs`. All endpoints require the authenticated avatar and return `OASISResult<T>`. OPORTAL uses these routes for its Eggs window.

| Method | Route | Result |
|---|---|---|
| GET | `/api/eggs/my-eggs` | Discovered egg collection belonging to the caller |
| GET | `/api/eggs/get-all-eggs` | The caller’s discovered collection; no global private-avatar enumeration |
| GET | `/api/eggs/get-current-egg-quests` | Active quests from the caller’s persisted egg settings |
| GET | `/api/eggs/get-current-egg-quest-leader-board` | Stored egg quest leaderboard entries ordered by score |
| POST | `/api/eggs/discover` | Discover and persist an egg; body is an `EggType` JSON value, with `name`, `locationId`, `locationName` and optional `discoveryMethod` query fields |
| POST | `/api/eggs/hatch/{eggId}` | Hatch an eligible egg from the caller’s stored collection |

`IsHatchable` is enforced by the native manager before changing or saving an egg. Collectible eggs return `IsError=true` and `EGG_NOT_HATCHABLE`. Missing or already-hatched eggs return a real error. A successful hatch returns the stored egg with `IsHatched=true`, `HatchedAt` and `IsSaved=true`. The current operation changes persisted hatch state; it does not imply every pet, reward or quest workflow has been implemented.

Read errors remain errors regardless of the legacy test-data setting. A successful empty collection is valid; an absent successful result returns `EGGS_READ_NO_RESULT`, and a controller exception returns `EGGS_READ_FAILED`. The discovered collection is stored through native Holon settings; quests and leaderboard data are also persisted through the same owner settings category. Native provider or malformed-data failures are returned as errors.

Native application hosts can use `SaveEggQuestsAsync(avatarId, quests)` and `SaveEggQuestLeaderboardAsync(avatarId, entries)`. Both write JSON-list strings to the owner’s `Eggs` category, keys `quests` and `questLeaderboard`, preserving the discovered collection. A missing key is an empty list, not a failed lookup. Quest identities must belong to the owner; leaderboard entries must identify real avatar IDs. The three-argument constructor accepts an explicit `ProviderManager` for scoped native applications. Automatic quest/reward game integration remains separate from these storage and UI operations.

For exact qualification scope and remaining work, see [the current acceptance report](../../../WIP/HyperDrive-Providers/OPORTAL_EGGS_2026-11-28.md).
