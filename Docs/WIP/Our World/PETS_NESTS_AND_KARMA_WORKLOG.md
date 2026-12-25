# Our World pets, nests, Cross-Time and Karma totals work log

The server side of the Our World pets work. The game's own log is `Docs/WIP/OurWorld-UI-OLand-Worklog.md` in the Our-World repo.

## Progress

| Item | State |
| --- | --- |
| Nests, pet care, Harmony Arena, Cross-Time gate, egg events (Gaia's `work/gaia-ourworld-gate`) | Merged to Development. Hosted check open |
| Occasional eggs from pet expeditions | On Development. Hosted check open |
| Fern's Seed (`TendSeed`) | On Development. Hosted check open |
| Karma totals and history from one complete record | On Development. Hosted check open |
| JavaScript SDKs | On the default branches, unpublished until the routes are live |

## 2026-12-24

- `work/gaia-ourworld-gate` had never been merged, so `pets/care`, `pets/arena`, `places/cross-time`, `portals/cross-time` and `competition/my-egg-events` returned 404 on the development servers. Merged in Core, STAR ODK, OGEngineClient and this repo.
- A returning pet now brings an egg home about one time in four, at most one per avatar per UTC day, only with nest or shelf space. These eggs never score in egg events.
- After Fern's rescue, `TendSeed` waters her buried seed once per UTC day. It flowers on the third day.
- Karma stats counted only the balance transactions, so older Karma was missing from Earned and Lost. Stats and history now combine the akashic record with any transaction it lacks, without double counting. Karma the total holds but neither list explains is returned as `unrecordedKarma`.
- The WEB6 MCP Karma tools changed the balance without writing the akashic record. They now write both.
- Five MCP tools added: `web4_cross_time_turn`, `web4_egg_incubate`, `web4_egg_nature_cleanup`, `web4_pet_care`, `web4_pet_arena_turn` (519 in total).
- The generated gRPC and GraphQL code, MCP route catalogue and Postman collection were regenerated. The generators ordered files differently on Windows and Linux, which would have made the CI staleness check fail; the order is now fixed.
- Tests: 627 selected Core, 78 selected WEB4 (2 skipped), 734 MCP and 107 OGEngineClient (2 skipped) passed. WEB5 builds with no errors.

## 2026-12-25

- Fixed: `TendSeed` refused avatars who rescued Fern alone in a park, because only the Cross-Time gate saved the rescue. `Story` and `TendSeed` now accept Fern in the inventory as proof and save it, which also repairs existing avatars. No request or response changed. 22 selected Core tests passed. Hosted check open.

## Open

- Run the checks in the game's `Docs/OUR_WORLD_PLAYTEST.md` against the development servers after they deploy.
- A WEB5 MCP tool for `competition/my-egg-events` does not exist; the route is reachable through `web5_api_call`.
