# Cross-Time Co-op · development contract

The WEB4 Places and WEB5 STAR Portals operations use the same Core manager. Both hosts must select the same authoritative provider with conditional create and revision writes. Unsupported writes must fail. Session state lives on a STARNET portal holon under ourworld.crossTime.v1. Never expose its metadata to clients. Verify generic Data API permissions before using real accounts.

| Surface | Operation |
| --- | --- |
| WEB4 | POST /api/places/cross-time, PlacesService.CrossTime, crossTime GraphQL mutation returning PlacesGraphQlResult |
| WEB5 | POST /api/portals/cross-time, GamesService.CrossTime, crossTime GraphQL mutation returning JSON text |
| Managed OGEngineClient | PlayCrossTimeAsync via STAR |
| JavaScript | oasis.places.crossTime or star.portals.crossTime |
| WEB6 MCP | web4_cross_time_turn forwards the caller's bearer token to WEB4 |

Send a bearer token. Never pass an avatar ID. Generate random UUIDs for sessionId and operationId. Keep the same operationId and arguments for a retry. For Read supply action and sessionId. The response contains the current revision, stage, role, allowed actions and team signals. Poll Read and refresh after conflicts. Private invitation codes are session IDs. Only share with a trusted friend.

1. Keeper opens at revision 0 with action Open and visitId from active nature presence. Guide joins with Join at revision 1. No position fields are transmitted to the teammate.
2. Keeper Align, Guide Divert, Keeper Power, Guide Defend, Keeper Lift, Guide Forge, Guide Bury. Each turn uses the latest revision. Send the active visitId on Keeper puzzle turns. Ready, Hold and Thanks are optional signals. TreeHelp advances a missing Guide turn.
3. Live gates expire after twenty minutes. Buried capsules remain available. Keeper Unearth needs an active visit at the original landmark, even on a later date. The team receives a blueprint discovery flag and the bloom state. This prototype has one capsule per session.
4. Keeper FindKey requires an active park visit after Bloom. The inventory manager uses a stable chapter operation per avatar. A lost response can be retried. An already consumed key cannot be granted again from a missing receipt item. The inventory write and gate update are separate operations. Test recovery before release.

## Fern's Seed

After the rescue, through a gate or alone in a park, action `TendSeed` waters the caller's own seed once per UTC day. Send a random `sessionId` and `operationId`; no gate or visit is needed. Both `Story` and `TendSeed` return `seedDays` (0 to 3) and `seedTended` (already watered today). A repeat on the same day changes nothing. The count is private to the avatar and awards no Karma or items. If the avatar has Fern in their inventory but no saved rescue, `Story` and `TendSeed` save it first.

## Limits

The server trusts active visit records. A fresh physical fix, curated safe area and guardian settings are release requirements. The invitation code grants the first Guide seat. No public matchmaking. The prototype does not issue competitive points, persistent crafted armour or Karma. Team signals and stages are independent of individual STAR quest completion. The supply template is author-only. Require signed gameplay evidence before using inventory events as proof of door completion.

## Qualification

Use two authorized development accounts plus an outsider. Verify cross-host create and join, simultaneous joins, stale revisions, duplicate writes, expiry, delayed return, denied reads and deleted inventory items. Check no raw location or avatar identity leaks through REST, GraphQL, gRPC, logs or generic data access. Confirm a Gold Key works with the consuming game without duplicate inventory operations.
