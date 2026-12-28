# Sandbox API

The public WEB4 sandbox lets a visitor try HyperDrive failover, replication, native data import and CQL with one click and no
account. Route: `api/sandbox`. These endpoints answer **404 everywhere except a node whose DNA has `OASIS.Sandbox.Enabled: true`**.
Design, cleanup rules and every setting: [SANDBOX_DEMO_AVATARS.md](../../SANDBOX_DEMO_AVATARS.md). Postman:
[WEB4-NativeData-Sandbox-CQL.postman_collection.json](WEB4-NativeData-Sandbox-CQL.postman_collection.json).

## Endpoints

| Method | Route | Auth | Does |
|---|---|---|---|
| POST | `/api/sandbox/session` | none | Creates a verified throwaway demo avatar (`<prefix><8 hex>`), routes it across the sandbox databases, signs it in, returns it with its JWT |
| DELETE | `/api/sandbox/session` | Bearer | Deletes the calling demo avatar and its holons from every sandbox database now. Returns `avatarRemoved`, `holonsRemoved`, `failures`, `providersSkipped` and `retained` (rows kept on purpose: subscription, usage, audit, access log, replication history). 503 means partly deleted: call again |
| GET | `/api/sandbox/faults` | Bearer | Providers this avatar has taken offline and when each returns |
| GET | `/api/sandbox/refusals` | Bearer | Requests each offline provider has refused for this avatar |
| POST | `/api/sandbox/providers/{provider}/offline?seconds=30` | Bearer | Simulates an outage: HyperDrive refuses this provider for this avatar only, so it must fail over. The database itself is not switched off. Seconds are clamped to the DNA limits |
| POST | `/api/sandbox/providers/{provider}/online` | Bearer | Brings it back immediately |
| POST | `/api/sandbox/native-demo` | Bearer | Idempotently writes the demo shop (customers, products, orders) so Native Data can import it |

A successful session response includes `metaData.sandboxRoutingProviders`. This is the comma-separated roster issued to that avatar for replication, failover and load balancing. The default roster is MongoDB, SQLite and Neo4j. Hosts can issue other admitted storage providers through `OASIS.Sandbox.Providers` with corresponding storage tariffs. Sandy (GPT)

In the browser, use the issued roster to choose an outage and read back the demo holon. The load response includes the serving provider in `result.metaData.hyperDriveRoute`. The same controls can route an original-owner private copy prepared from a CQL source. The displayed serving provider identifies the store that actually served that copy. Sandy (GPT)

## HoloNET sandbox

Fixed HoloNET operations on the Holochain conductor WEB4 runs for HoloOASIS: the "With WEB4" mode of [sandbox.holonet.oasisomniverse.one](https://sandbox.holonet.oasisomniverse.one).
Route: `api/sandbox/holonet`. These answer 404 on a node that does not run it. Sign in with `POST /api/sandbox/session` first.

| Method | Route | Auth | Does |
|---|---|---|---|
| GET | `/api/sandbox/holonet/status` | none | Whether the conductor is stopped, starting or running. Asking does not start it. `expectedSeconds` is how long the last start took, or null if none has been measured |
| GET | `/api/sandbox/holonet/data` | Bearer | This visitor's own keys and values |
| PUT | `/api/sandbox/holonet/data/{key}` | Bearer | Saves one: `{ "value": "..." }` |
| DELETE | `/api/sandbox/holonet/data/{key}` | Bearer | Deletes one |
| GET | `/api/sandbox/holonet/board` | Bearer | The latest messages on the board all visitors share |
| POST | `/api/sandbox/holonet/board` | Bearer | Posts one: `{ "name": "...", "text": "..." }` |
| POST | `/api/sandbox/holonet/records` | Bearer | Saves a record with HoloNET, then reads the same record back with WEB4's HoloOASIS provider: `{ "text": "..." }`. Returns both, and `same` |
| POST | `/api/sandbox/holonet/demos/{name}` | Bearer | Runs the `api`, `client` or `orm` demo and returns its output |
| POST | `/api/sandbox/holonet/compare` | Bearer | Times the same save, load and delete: `{ "runs": 20 }` (5 to 30). Returns p50, p95 and errors, and the host's size, region and conductor version |
| POST | `/api/sandbox/holonet/hypernet` | Bearer | Starts a HyperNET run: `{ "players": 4 }` (2 to 6). Returns its `id` |
| GET | `/api/sandbox/holonet/hypernet/{id}?after=0` | Bearer | What has happened in this visitor's run from event number `after`, with the measured latency |

- The first call starts the conductor if it is stopped, which can take minutes. After `OASIS.Sandbox.Sidecars.IdleMinutes` without use the sandbox stops.
- The sandbox's apps on the conductor are separate from HoloOASIS's: their names start with `sbx-` and they have their own network seed. They are deleted, with everything in them, when the sandbox stops or at the latest when it next starts.
- A separate process beside WEB4 does the work. If it or the conductor fails, these calls answer 503 or 504.
- Limits (429 when exceeded): 240 requests and 6 demo or HyperNET runs a minute from one address. Keys, values and posts are size-limited; the message says how.
- All the players in a HyperNET run are on the same host, so its latency does not include the internet between real players.
- To run it on a node: an image built with `OASIS_SANDBOX_RUNTIMES=true`, `OASIS_SANDBOX_HOLONET=true`, the HoloOASIS conductor on (`CQL_HOLOOASIS_LOCAL_DEMO`), and `OASIS.Sandbox.Enabled` and `OASIS.Sandbox.Sidecars.OnDemand` on in the DNA.
  The service's source is `sandbox/` in the HoloNET repository, at `HOLONET_SANDBOX_COMMIT` in `Docker/oasis-dependency-versions.env`.

## Availability

`DELETE /api/sandbox/session` is available once this WEB4 revision is deployed. The MCP `web4_api_call` route list gains it only with the next WEB6 deploy.

## Limits and cleanup

- Session creation is limited per address per hour and per day across the sandbox (HTTP 429 with the reason).
- Offline durations are bounded by `ProviderOfflineMinimumSeconds` / `ProviderOfflineMaximumSeconds`.
- A demo avatar older than `DemoAvatarRetentionMinutes` is deleted by a background sweep **together with everything it owns**: holons on every sandbox provider, imported data, saved mappings and saved connections. Only avatars matching the DNA username prefix **and** email domain, of type `User`, are ever touched.

## DNA (`OASIS.Sandbox`)

`Enabled`, `Providers`, `DemoAvatarUsernamePrefix`, `DemoAvatarEmailDomain`, `DemoAvatarRetentionMinutes`,
`CleanupIntervalMinutes`, `CleanupInitialDelayMinutes`, `MaximumAvatarsRemovedPerSweep`, `ProviderOfflineDefaultSeconds`,
`ProviderOfflineMinimumSeconds`, `ProviderOfflineMaximumSeconds`, `DemoNeo4jLabel`, `MaximumSessionsPerAddressPerHour`,
`MaximumSessionsPerDay`. Defaults and meanings: [OASIS_DNA_Reference.md](../../OASIS_DNA_Reference.md#sandbox).

---

**← Back to the [WEB4 API index](README.md)**
