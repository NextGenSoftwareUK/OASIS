# STARNET seed runbook

After a database wipe, or on a fresh environment, STARNET is empty, so the STARNET store, the OPORTAL Games popup and the STAR CLI show nothing. The STARNET seed puts OASIS's own base content back. It replaces the old manual STAR CLI steps.

## What it seeds

The list lives in `Scripts/StarnetSeed/seed/starnet-seed.json`. Edit that file to add or change content.

| Kind | Entries |
|---|---|
| Runtimes | OASIS Runtime, STAR Runtime, Edge Runtime |
| Libraries | OGEngineClient, OGLib |
| Games | Our World, plus every OGame in `OASIS Omniverse/OGames` (ODOOM, OQuake, OQuake2, OQuake2-RTX, OQuake3, ODOOM3, ODOOM3-BFG, ODoom64, OHeretic, OHexen, OHexenII, OStrife, OWolf3D, ORtCW, ODuke3D, ODuke3D-RT, OBlood, OExhumed, OShadowWarrior, OShadowWarriorRT, OHalfLife, OMorrowind, OMineCraft) |
| Inventory items | Red Key, Blue Key, Yellow Key (the cross-game keys) |
| Quests | Keys Across Worlds (ODOOM to OQuake), Omniverse Explorer (ODOOM, OQuake and Our World) |

A unit test fails if a folder in `OASIS Omniverse/OGames` has no games entry, so a new OGame can't be left out by mistake.

## How it works

`Scripts/StarnetSeed/starnet_seed.py` signs in through WEB5 (`POST /api/avatar/authenticate`). For each entry it then calls `POST /api/<kind>/create` and `POST /api/<kind>/{id}/publish`. The STAR managers store everything as holons, so nothing is written to the database directly.

It is idempotent. Entries are matched by name, ignoring case:

- an entry that exists and is published is skipped;
- an entry that exists but isn't published gets published;
- only missing entries are created.

A second run changes nothing.

## Run it

Sign in as the avatar that should own the content. The script reads `STARNET_SEED_USERNAME` and `STARNET_SEED_PASSWORD`; if either is missing, it asks, and the password prompt is hidden. Credentials and tokens are never printed.

```bash
python3 Scripts/StarnetSeed/starnet_seed.py --env dev --dry-run     # show what would change
python3 Scripts/StarnetSeed/starnet_seed.py --env dev               # seed dev
python3 Scripts/StarnetSeed/starnet_seed.py --env dev --expect-no-changes   # confirm nothing is left to do
```

Other options:

- `--env staging`: seed staging.
- `--base-url <url>`: seed any WEB5 host, for example a local one.
- `--only games runtimes`: seed only those kinds.
- `--report seed.json`: save what happened as JSON.

Production (`--env live`) also needs `--i-have-davids-approval`, and David must have said yes first.

On a cold Railway service the first call can take about 30 seconds while the service wakes, so the client timeout is 180 seconds.

## Tests

- Unit tests: `python3 -m unittest discover -s Scripts/StarnetSeed -p 'test_*.py'`. They check the seed-file rules (every OGame is listed, the runtimes are present, quests point at seeded games) and the create, publish and skip logic.
- Integration test and harness: the `.github/workflows/starnet-seed.yml` workflow publishes the real WEB4 and WEB5 APIs and starts them on a throwaway MongoDB container. It registers a throwaway avatar and runs the seed twice. The second run must change nothing, and every entry must then be listed and published with no duplicates.
