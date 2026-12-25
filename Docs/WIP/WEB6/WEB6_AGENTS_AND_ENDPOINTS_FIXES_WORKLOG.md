# WEB6 agents and endpoints fixes: work log

Branch `fix/web6-agents-and-endpoints` in the parent repo, the WEB6, OASIS API Core and STAR ODK submodules, the WEB6
SDK repo (`OASIS-API-Javascript-Package-WEB6`) and `OASISDocsWebsite`. Not pushed.
Owner: fix builder for batch B24 (Claude).

Progress: 11/11 items written and committed on the branch (item 11 needed no code: already fixed at the integration tip).
Tests: WEB6 Core unit tests 380/380 and MCP tool tests 723/723 pass; WEB6 API integration tests for the changed areas 18/18.

| # | Item | Status |
|---|---|---|
| 1 | Holonic BRAID library: who may write it, whose graphs are read, prompt fencing | done |
| 2 | Agent run, feedback and skill evolve keep data on a record the caller owns | done |
| 3 | FAHRN task type closed set; A2A limits, quotas, paging; A2A task ids and event streams | done |
| 4 | Orchestrator adapters: public hosts only, pinned connections, sealed tokens, no downstream bodies | done |
| 5 | Callback, document, audio and schedule webhook URLs through the pinned guard | done |
| 6 | One address classification for WEB6 outbound calls (Core guard plus special-purpose ranges) | done |
| 7 | GraphQL authentication and resolvers that take the avatar from the token; gRPC avatar context | done |
| 8 | Letta agent id, holonic memory parent owner check, gRPC external memory delete, batch owners as holons | done |
| 9 | Avatar detail update field list; vault key from DNA or environment, required at startup | done |
| 10 | External memory metering, one admin check, no internal error text, stream lifetime, per-receiver webhook secrets, symbiosis owner, worker liveness | done |
| 11 | Remaining MCP and STARNET items from merged branches | already fixed at the integration tip (evidence below) |

## 2026-12-21

- Items 1 to 4 and 6 written: BRAID graphs are reserved system records with an Avatar or Shared scope (only a Wizard
  publishes Shared graphs); a caller reads its own graph or a Shared one, never another avatar's; graph text is rendered
  in a fence it cannot close; diagrams are capped at 8000 characters. SkillOpt data moved to a per-(avatar, agent) record
  the avatar owns, written with `SaveHolonForCallerAsync`; the agent must be a registered FAHRN agent or a holon the caller
  created. FAHRN task types are a closed set at every boundary and category scores are stored as JSON. A2A has field
  limits, inbox and open-task quotas, a paged directory read from a short-lived snapshot, per-avatar protocol task ids and
  bounded event streams. Orchestrator adapters are validated, pinned, sealed and report failures without downstream
  bodies. The WEB6 address guard uses the Core classification plus the special-purpose ranges.
- Legacy data: SkillOpt metadata written on agent holons before this change is not read any more (no migration path; an
  agent's skills start again on the caller's own record). BRAID graphs saved before the change carry no scope and are
  treated as owned by their creator. Orchestrator tokens stored in clear are sealed in place the first time the adapter is
  invoked. A2A protocol tasks stored under the old global id are not found (tasks are short-lived).
- Item 5: batch, fine-tuning and video callback URLs are checked before the job starts and delivered through the pinned
  public-only client without redirects; document and audio URLs are fetched through the same client with a size limit;
  schedule webhooks connect only to the address that was checked.
- Item 7: every hand-written GraphQL field takes the avatar from the validated token (`Web6GraphCaller`); avatar id
  arguments are deprecated and must be the caller's own; shared-data fields need an administrator (`Web6Admin`: operator
  key, subscription admin or stored Wizard; a role claim alone is not accepted). A reflection test fails when a new
  resolver skips the caller check. gRPC `GetAvatarContext` uses the caller, or another avatar only for an admin.
- Item 8: Letta always uses one agent per avatar; Mem0 and Zep scope `userId` inside the caller's own memory and refuse
  malformed values. A holonic memory parent must be the Earth holon or a memory holon the caller owns, and propagation
  saves the parent through the caller-checked write. gRPC `DeleteExternalMemory` deletes as the caller. Batch and
  fine-tuning job owners are OASIS records (reserved metadata key `Web6JobOwner`) instead of an in-memory dictionary.
- Item 9: `web4_avatar_update_detail_by_*` change only the listed profile fields (Email and Username for a Wizard); every
  other field keeps its stored value. Provider keys and orchestrator secrets are sealed with AES-GCM under the vault key
  from DNA `OASIS.Web6.VaultKey` or `WEB6_VAULT_KEY`; WEB6 refuses to start without a valid key. Stored keys from the old
  scheme are refused and must be saved again. Owner action: `WEB6-VAULT-KEY-2026-12-21` in ACTIONS-FOR-DAVID.
- Item 10: external memory search, add and delete are metered on REST, GraphQL, gRPC and MCP and refused before sending
  while metering is on; internal errors return a fixed message with an error id on REST and gRPC, and the MCP REST client
  passes on only the route and the API's own reason; telemetry SSE and WebSocket sessions end at a time limit or when the
  token expires, WebSocket sessions have an idle timeout and bounded history; each job caller signs its own webhooks with
  `callbackSecret` (the platform-wide secret is no longer read); the symbiosis hint reads only the caller's own WEB7
  session with the caller's token; the schedule worker retries with backoff and `/v1/health` reports worker state (503
  when a worker stopped).
- Item 11, checked at the integration tip (WEB6 `b170859`, which is this branch's base plus one test commit): the
  register tool lets anyone register only a User avatar (other types go through the stored-Wizard check) and there is no
  authenticate tool any more; chat start always puts the caller first; video start, join and end are bound to the caller
  (`callerAvatarId` and `avatarId` are forced) and the initiator is always a participant; token burn, lock and unlock pass
  the caller to the wallet manager; FAHRN agent registration needs a stored Wizard and agent records are reserved system
  records; the hosted MCP server refuses STARNET download and install paths (`ServerFiles` server mode, checked at
  startup).
- Surfaces: WEB6 REST reference (GraphQL and gRPC sections too), AI providers page, MCP tool reference and catalogue
  (regenerated), WEB6 Postman collection (regenerated; the generator now keeps the WEB6 descriptions it used to drop),
  Railway variables page, DNA reference, SDK A2A directory routes (they pointed at routes WEB6 does not serve) and the
  docs website health and SDK pages. The learn website has no tutorial using the changed routes.
- Open: the A2A recipient block list needs a product decision; Kafka adapters still use SASL plain and resolve brokers
  at connect time; batch and fine-tuning webhooks fire only at submit time; schedule webhooks are unsigned;
  `MongoAgentScheduleStore` uses MongoDB directly (not part of this batch); the WEB4 REST avatar profile route still takes
  a full AvatarDetail (WEB4, not part of this batch).

## 2026-12-22

- Final run: WEB6 Core unit tests 380/380, MCP tool tests 723/723 (both through the shared build slot). Fixed on the way:
  `/v1/health` read worker state after the reply was built (a lazy projection), so a worker's state could change between
  the check and the reply; the health snapshot is now copied under each worker's lock. The BRAID lookup test opened a
  second store fixture in another folder from the one the manager writes to; it now uses the collection's store. The
  MCP wallet tests failed because the STARNET path tests left their store registered; that test fix was already on the
  integration tip (WEB6 `b170859`) and the branch now includes it.
- WEB6 commits: `2d34223` (BRAID, SkillOpt), `0459690` (task types, A2A, adapters, outbound guard), `a93daa2` (GraphQL and
  gRPC caller, memory, jobs, profile fields, vault key), `90cce67` (metering, error replies, streams, webhook secrets,
  worker health, catalogues). Core `b9081d1`, STAR ODK `c6ab90c`, SDK `93fe47e`, docs website `5718161`.
- Not done (stopped by the owner's instruction to finish and report): the red run on the old code for each new test
  (only green runs are recorded), the SDK red run, the HyperDrive reserved-record tests (not run), and the WEB6 MCP
  game, mission and seeds tools still building their managers from the `avatarId` argument instead of the caller (next
  round). Docs are on this branch only: nothing is pushed, so they are not yet on Development or master.

## 2026-12-22 (round 2 follow-up, Sonnet session)

- WEB6 MCP game, mission and seeds tools that take `avatarId`: checked. The hosted MCP call path runs `McpIdentityBinding.Bind` before any tool runs; it fills an empty `avatarId` with the caller's and refuses any other id from a non-Wizard (`BoundIdentityParameters`, with a test that every identity-like parameter is either bound or listed as an intended target). The manager built from that argument is therefore always the caller's for a non-Wizard. No code change; the old note that these tools "build managers from the argument" is closed.
- Still open: red runs on the old code for the new tests; the HyperDrive reserved-record tests; the product points (A2A block list, Kafka SASL plain, batch webhooks fire only at submit time, unsigned schedule webhooks); `MongoAgentScheduleStore` talks to MongoDB directly, against the all-data-is-holons rule. Moving it means an `IAgentScheduleStore` backed by holons with an atomic, revision-checked claim of one due schedule per worker and a run list per schedule; the three-databases branch (`three-databases-c84c7a`) is converting the other direct stores the same way (`HolonUsageOutboxStore`), so this store should follow its pattern in that branch rather than a second design here.

### 2026-12-22 (round 3): migration of provider keys stored by the first vault

- The first vault stored provider keys as base64 of the key XORed with `WEB6_VAULT_KEY` or, when unset, the fixed string `oasis-web6-default-vault-key-2026`. `WEB6_VAULT_KEY` is not set on dev, staging or production, so every stored value is readable by anyone with the public source. The sealed format (`w6sb1:`) refuses such values, so they would have become unreadable.
- New `LegacyVaultFormat.TryOpen` reads the old format (default key, then the environment value if one was set; the result must be well-formed text, because the old format has no integrity check). `KeyVaultManager.ConvertLegacyValues` seals each legacy value for its avatar and provider; sealed values and other metadata are left alone; values that match neither format are reported and left unchanged.
- On read: `LoadProviderKeyAsync` opens a legacy value, seals it in place and returns the key, so no readable copy stays behind after the first use.
- Sweep: `KeyVaultManager.MigrateAllAsync` runs in the background at WEB6 start, converts every avatar that has legacy values, and is safe to repeat (failures are retried on the next start). Orchestrator adapter tokens were stored in clear and are already sealed in place on first use.
- Tests (17/17 in the vault, secret box and adapter key leak filters): the old format is never read by `Open`; the helper reads default-key and environment-key values and refuses sealed, non-base64 and non-text values; conversion seals for the right avatar and provider only, leaves sealed and unrelated values, reports unreadable ones, and a second run converts nothing. The WEB6 WebAPI host builds.
- Treat every stored provider key as exposed (the old key was public): see ACTIONS-FOR-DAVID `WEB6-VAULT-ROTATE-2026-12-22`.


## 22 December 2026 - Sonnet 5.5 (Claude): schedules moved from a Mongo collection to holons

- `MongoAgentScheduleStore` (direct MongoDB collections `web6_agent_schedules` and `web6_agent_schedule_runs`, a RED LINE breach) is removed. `HolonAgentScheduleStore` stores each schedule and each run as a system holon through the HolonManager (`web6AgentSchedule`, `web6AgentScheduleRun`), indexed by owner, status and schedule metadata.
- The run lease is taken with `UpdateSystemRecordAsync` (revision-checked read-modify-write): the decision re-reads the record, claims only while the run is still due and the lease free, and copies `NextRunAtUtc` into `LeasedDueAtUtc` in the same write. Completing a run needs the same lease owner and due time; a `recovery-required` outcome never overwrites a recorded run. Definitions cannot change while a lease is held. Deleting is owner-checked.
- Core: the two entity types and four metadata keys are reserved owned records (`SystemHolonWrites`), so the public data API cannot plant a schedule that a worker would then run; `ReservedSystemRecordsTests` covers both types.
- `IAgentScheduleStore` is now its own file; `Program.cs` registers the holon store; the UsageProtocol test project links the new files and `Web6WorkerHealth.cs` (it did not compile without it) and its real-store lease test (16 concurrent claims across two store instances yield one lease) now runs against the holon store over the real Mongo provider.
- Built: UsageProtocol.Tests and the WEB6 WebAPI host compile. NOT run here: that test needs a disposable MongoDB (`SUBSCRIPTION_TEST_MONGODB_URI`), which runs in CI, not on this PC.
- Open: schedules already stored in the old Mongo collections are not copied across. The feature is recent; if production holds any, a one-off copy script in `Scripts/` is needed before the first deploy (decision for David/Tech Lead). `ClaimDueAsync` loads all active schedules to pick the due ones (no range query in the Data API); fine for the 50-per-avatar cap, to be indexed in Core later.

## 2026-12-22 - schedule copy tool (Atlas (Claude))

- Added `LegacyScheduleCopy` (WEB6 host) and `Scripts/Migrations/copy_web6_schedules.sh`: copies schedule definitions from the old Mongo collection `web6_agent_schedules` into holons, ids kept, already-copied schedules skipped, old collection only read, dry run unless `--apply`. Run history (`web6_agent_schedule_runs`) is not copied. The host builds. The copy itself has not been run or tested against a real store (needs the old database and a booted OASIS; CI or David's yes). Entry added to ACTIONS-FOR-DAVID (WEB6-SCHEDULE-COPY-2026-12-22).

## 23 December 2026 - real-store schedule lease run locally (Atlas (Claude))

- CI is stalled, so the Mongo-backed schedule tests ran on this PC against a labelled, disposable MongoDB 7 replica set in Docker (container `atlas-claude-realstore-mongo`, port 27418; not the shared Atlas cluster). `dotnet run --project WEB6/NextGenSoftware.OASIS.Web6.UsageProtocol.Tests` with `SUBSCRIPTION_TEST_MONGODB_URI` pointing at it.
- First run FAILED: 16 concurrent lease claims hit a Mongo write conflict on the per-record migration gate; the provider returned `COSMIC_CONCURRENT_WRITE` (aborted before commit, nothing written) and `UpdateSystemRecordAsync` only retried on `COSMIC_CONCURRENCY_CONFLICT`, so the claim surfaced as an error.
- Fix (Core): `UpdateSystemRecordAsync` also retries on `COSMIC_CONCURRENT_WRITE`. `HolonAgentScheduleStore` now passes the underlying exception on when it throws, so the cause is no longer lost.
- Second run PASSED: 2183 pricing/reservation/identity/concurrency/scope assertions and 71 delegated-execution and scheduler assertions, including 16 concurrent claims yielding one lease.
- Every owner of `UpdateSystemRecordAsync` (Messaging settings, COSMIC records, GeoHotSpot trigger state, geo/score records) benefits once the Core change is merged into their branches.
