# WEB4 sandbox integration for COSMIC/CQL provider demos

Required by the user30October2026. Applies to every provider demo produced by this
work, existing and future, including the first10content-query providers. A local
C#/HTTP/browser demo is not proof that the provider works in the public sandbox.

This recovered roadmap preserves the original acceptance scope. Its dated
observations and counts are historical. Use [current status](CURRENT_STATUS.md)
for current evidence. The pending LocalFile HyperDrive point-routing check
is deferred behind the priority provider demos as of 10 November 2026.

Carry forward accepted checks. EOSIO, SOLID and TON each passed both public
presets in the live Development browser. Their private MongoDB paired
presets still require the original prepared session. Hedera's earlier full public browser preset returned HTTP 504. On Development
deployment 91493edb, a public visitor confirmed catalogue availability, native
HTTP 3/2, and paired HTTP 3/2 with zero MongoDB copies. The public browser subset rendered two rows. The full preset again returned HTTP 504. The next Hedera gate is
the full public browser preset, followed by the original owner's private paired
presets. Keep the earlier activation cancellation as release-specific evidence.
TRON and Supabase still await their reviewed access.


Sandbox accounting migration: the pinned Core conditional unit of work can hold a unique avatar key and atomically commit the subscription with its audit holon. Retirement must delete against the same provider revision that admission advances and commit its audit holon in that transaction. Preserve exact-issuance replay and reject conflicting lifetimes. Sandy (GPT)
The isolated Mongo fixture uses the database name from Development DNA. Issuance, leases, settlement, expiry, retirement and owner-only history are in [CI 49762621858](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49762621858) after the test-project compile correction. The normal WEB4 repository path is included. Browser acceptance remains 0/6. Sandy (GPT)

## Top-priority Supabase demo

Use the existing SupabaseOASIS provider and retained local PostgREST/MongoDB
evidence. The next gate is qualification against the reviewed hosted teaching
source, followed by Development HTTP and browser acceptance. See the
[Supabase MVP evidence and requirements](SUPABASE_CQL_MVP.md#development-web4-candidate).

## Observed integration points

- Frontend: `C:/Source/Web4Site/web4-sandbox.html` (separate repository).
  Read-only inspection of its clean local main checkout found a three-provider
  list and a CQL playground labelled coming next. This is local-source evidence,
  not a claim about the latest live deployment. Fetch/reconcile before editing.
- Backend: `ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Controllers/SandboxController.cs`.
- Sessions/routing/cleanup: DNA `OASIS.Sandbox.Providers`, Core SandboxOptions and
  SandboxAvatarCleanup; existing [demo-avatar guide](../../Devs/SANDBOX_DEMO_AVATARS.md).
- Configuration generator: `Scripts/Sandbox/build_sandbox_dna.py`, currently lists
  MongoDBOASIS/SQLLiteDBOASIS/Neo4jOASIS and sets Legacy mode in this checkout.
  Document that generator/deployed-V2 discrepancy; verify actual current deployment
  settings before use. Legacy implementation changes remain out of scope.
- CQL: existing WEB4 `/api/data/query-cql` and federation API, HolonManager and
  provider capability admission; reuse these rather than creating another engine.

## Required coverage

1. First content-query group: MongoDB,SQLite,Neo4j,PostgreSQL,SQL Server,Oracle,
   Azure Cosmos DB,AWS DynamoDB,Elasticsearch,Solr. See
   [content-query scope](CONTENT_QUERY_DEMO_ROADMAP.md).
2. Reconcile all existing scoped demo providers in the
   [provider inventory](CQL_ALL_PROVIDER_MVP_INVENTORY.md). Current track evidence covers 196/226. [Live routing and query coverage](GPT_SANDBOX_TRACK_9_ROUTING_COVERAGE.md). Sandy (GPT)
   Counted once per provider identity. The original 62 identities come from the historical inventory. Later CI receipts for those identities refresh their evidence. See the [baseline reconciliation](GPT_SANDBOX_TRACK_9_LEDGER.md#provider-count-reconciliation). Sandy (GPT)
3. Include sandbox integration in acceptance for each subsequent provider demo.

Mongo/SQLite/Neo4j are locally configured as sandbox routing providers; that alone
does not certify every query or the current deployed page. Other provider demos
are a sandbox integration backlog unless linked deployment/runtime proof exists.
Hosted Azure remains pending/free-only. Local emulators/validators are labelled
as such and do not imply hosted cloud/public-chain availability.

## Implementation and acceptance

- Establish provider discovery/configuration shared with the API, exposing only
  safe capability/readiness metadata. Avoid another manually divergent UI list.
- Each provider gets its supported CQL presets, readable C# and HTTP examples,
  scope/consistency limits, result provenance and explicit unavailable/rejected
  capability states. Include the new name/description/metadata predicates where
  supported, plus the Mongo-paired federation preset.
- Keep query/demo selection distinct from the sandbox's avatar/session and
  HyperDrive routing list. Adding a read-capable provider must not implicitly make
  avatar creation, replication or cleanup depend on unsupported CRUD operations.
- Configure an actual reachable sandbox-native runtime, server registration and
  CQL adapter/allowed scope. A dropdown option or local test is not runtime proof.
- Retain per-visitor authorization/isolation and bounded work. Trusted record
  catalogues and actor identity remain server-owned; never accept grants from a
  browser DTO. No production data or provider credentials in the page.
- Verify seed/source ownership, cleanup or explicitly read-only fixture policy for
  each provider before enabling visitor writes. Do not substitute partition/table
  deletion for unsupported record deletion.
- Exercise the actual sandbox page -> authenticated WEB4 API -> native provider ->
  result, including filtered multi-record queries, federation/provenance, denied
  capabilities, missing/unavailable providers and visitor isolation.
- Test existing three-provider session/routing/cleanup behavior after integration;
  adding a new query provider must not break existing demo avatars.
- Capture linked test/deployment/browser evidence and update the provider report,
  current status and inventory. Distinguish local-demo verified, sandbox wiring
  pending, configured-unavailable and sandbox verified. Do not relabel all62as
  sandbox-ready without independent proof.
- Reuse approved free resources and record their lifecycle in the cleanup ledger.
  Coordinate only shared Core/Shared public API changes; preserve concurrent work.
  Integrate verified deployment batches at the agreed cadence.

## Track 9 handover

4 December 2026 (Cancun). The published count remains **62/226**. The three Hedera teaching accounts passed a direct mirror readiness check. The original-owner private paired-browser gate remains open. [Track 9 ledger](GPT_SANDBOX_TRACK_9_LEDGER.md). Sandy (GPT)

Hedera, EOSIO, and TON passed native-provider HTTP checks in GitHub Actions with native 3/2 and private paired 5/4. The tests use real provider endpoints and MongoDB, with controlled identities and mocked usage admission. Shipping sandbox acceptance remains open. ActivityPub also passed its isolated teaching-host HTTP pairing with three public Mastodon rows, two private MongoDB rows, and exact fixture cleanup. IPFS passed its isolated teaching-host HTTP test with three encrypted Kubo rows, two private MongoDB rows, and exact fixture cleanup. SOLID passed isolated teaching-host pairing with three private Pod rows, two private MongoDB rows, and exact fixture cleanup. Original-owner private paired-browser verification remains open for SOLID, IPFS, and ActivityPub. EOSIO and TON passed the shipping sandbox with real public native queries (3/2), original-owner private browser pairing (5/4), two exact copies on each replica, and zero foreign private rows. Both new provider identities advanced the track to **64/226**. [Real shipping-browser CI 47488339206](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47488339206). Telos and Stellar then passed the same gates and raised the count to **66/226**. [Real shipping-browser CI 47491266547](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47491266547). Hedera, Algorand and Bitcoin completed the same shipping browser and replica gates, bringing verified progress to **69/226**. [Real shipping-browser CI 47492167478](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47492167478). Arweave, Zcash and Radix passed the same exact-owner gates and advanced the count to **89/226**. [Real shipping-browser CI 47492535069](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47492535069). Cardano, Starknet and MultiversX passed all four gates, raising verified progress to **75/226**. [Real shipping-browser CI 47494046878](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47494046878). [Track 9 ledger](GPT_SANDBOX_TRACK_9_LEDGER.md). Sandy (GPT)

The 62/226 baseline comes from the historical provider demo inventory. The thirteen additional providers passed the shipping API, native browser, original-owner private paired browser, and exact replica gates in a single real-engine CI fixture. The historical hosted cohorts are preserved separately. Sandy (GPT)

## Current next step

Audit existing CQL/API capabilities for the approved10-provider content-query set
and map the missing sandbox API/UI/runtime pieces. Implement the sandbox CQL
playground/provider integration alongside that query work, then reconcile remaining
existing demos. Keep unsupported providers visibly pending rather than fabricating
results. The CQL client is now implemented in the existing Web4Site checkout; see the
[current host admission gates](SANDBOX_CQL_ADMISSION.md) and client milestone below.

[Current status](CURRENT_STATUS.md) / [content-query roadmap](CONTENT_QUERY_DEMO_ROADMAP.md).

## CQL tab implementation — 30 October 2026

Existing `C:/Source/Web4Site` on `work/cosmic-cql` now contains the first working
CQL client: editable bounded JSON, three core provider selectors, seven presets
(browse, name, description, metadata, AND/OR, count and named federation), actual
response/provenance display, operation identity, cancellation and session clearing.
No other provider is represented as hosted/enrolled merely because its local demo passed.

Client controls: 11 Node tests pass, including stale-session response suppression,
stored HTML rendered as text, cancellation without retry, UTF8 request bounds and
mandatory idempotency keys. `node --test cql-playground.test.cjs` in Web4Site.
These controls do not prove native query execution.

Real browser -> existing dev WEB4: demo authentication succeeds; row query returns
HTTP503 `CQL_ADMISSION_REQUIRED`. No fake rows, alternate endpoint or bypass added.
This remains **red for a successful public CQL demo**. Evidence is regenerable in
`C:/Source/OASIS-cosmic/TestResults/Web4SandboxCqlCurrent`.

Exact next step: inspect deployment enrollment for `PREPARED_STORAGE_ADMISSION_JSON`
and `SUBSCRIPTION_USAGE_ENABLED`, retaining the existing local reservation authority,
Mongo usage outbox and settlement worker. Enroll exact row/scalar/federation paths
with explicit operator tariffs and sufficient bounded provider-attempt reservations;
do not copy illustrative commercial rates or disable admission. Then rerun real
browser queries with owned records on Mongo/SQLite/Neo4j before expanding the selector.
The route rejects before provider lookup, so this failure is not proof of a native
provider defect. Hosted configuration and successful query verification remain open.

Evidence `TestResults/Web4SandboxCqlCurrent/node-tests.log`: 1088 bytes, SHA256 `9929f2fd78fab982e1c0a20fc143c361a5356d1ca1706e0f18072645c33b402a`.

Evidence `TestResults/Web4SandboxCqlCurrent/browser.png`: 204979 bytes, SHA256 `3ac4a4a5c3181914d1707b5ed827694a8f3075b6b7f66b2742e22396a77e02db`.

Follow-up: [host admission root causes, tested free profile and remaining deployment/subscription gates](SANDBOX_CQL_ADMISSION.md).
10 November: the five-reader Development batch is deployed. Ronin, Immutable zkEVM, Flow, EAS and Sign Protocol passed the exact public HTTP full/subset presets (3/2), both native and paired, on 4907da23. Browser rendering and original-owner private copies/replicas remain separate acceptance gates.
All five public browser full/subset presets also rendered 3/2 rows. Private paired browser and replica qualification remain open.
Five-reader paired browser check: a public visitor rendered 3/2 rows from the MongoDB-paired presets for Ronin, Immutable zkEVM, Flow, EAS and Sign Protocol. Earlier exact API evidence established zero visible MongoDB copies. Original-owner paired browser and replica checks remain open.


XRP Ledger and Aptos passed all four track gates in [real CI 47494383281](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47494383281). Stacks, Celestia and Akash passed all four track gates in [real CI 47495297064](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47495297064). Abstract and zkSync passed all four track gates in [real CI 47496041463](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47496041463). ActivityPub independently passed the same gates with exact typed replies metadata in [real CI 47494659539](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47494659539). It already counts in the baseline. Sandy (GPT)


Filecoin, Bluesky, ENS and ThreeFold passed all four gates in [real shipping-browser CI 47505179303](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47505179303). Pinned shipping API and Web4Site passed native full/subset 3/2 and original-owner private browser pairing 5/4. Two exact copies were verified in each of SQLite and Neo4j. The foreign visitor saw zero private rows, both sandbox sessions revoked, and owned runner resources were removed. Sandy (GPT)


Hyperlane, QuestDB and Wormhole passed all four gates in [real shipping-browser CI 47505387174](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47505387174). Pinned shipping API and Web4Site passed native full/subset 3/2 and original-owner private browser pairing 5/4. Two exact copies were verified in each of SQLite and Neo4j. The foreign visitor saw zero private rows, both sandbox sessions revoked, and owned runner resources were removed. Sandy (GPT)


Sei and Berachain passed all four gates in [real shipping-browser CI 47505997053](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47505997053). Pinned shipping API and Web4Site passed native full/subset 3/2 and original-owner private browser pairing 5/4. Two exact copies were verified in each of SQLite and Neo4j. The foreign visitor saw zero private rows, both sandbox sessions revoked, and owned runner resources were removed. Sandy (GPT)


Chainflip passed all four gates in [real shipping-browser CI 47506348208](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47506348208). Pinned shipping API and Web4Site passed native full/subset 3/2 and original-owner private browser pairing 5/4. Two exact copies were verified in each of SQLite and Neo4j. The foreign visitor saw zero private rows, both sandbox sessions revoked, and owned runner resources were removed. Sandy (GPT)


Blockscout passed all four gates in [real shipping-browser CI 47506545706](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47506545706). Pinned shipping API and Web4Site passed native full/subset 3/2 and original-owner private browser pairing 5/4. Two exact copies were verified in each of SQLite and Neo4j. The foreign visitor saw zero private rows, both sandbox sessions revoked, and owned runner resources were removed. Sandy (GPT)


Matrix passed all four gates in [real shipping-browser CI 47506642846](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47506642846). Pinned shipping API and Web4Site passed native full/subset 3/2 and original-owner private browser pairing 5/4. Two exact copies were verified in each of SQLite and Neo4j. The foreign visitor saw zero private rows, both sandbox sessions revoked, and owned runner resources were removed. The independent CI uses three public room aliases with complete routing lists that fit the browser snapshot limit. Sandy (GPT)


Eclipse passed all four gates in [real shipping-browser CI 47507627413](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47507627413). Pinned shipping API and Web4Site passed native full/subset 3/2 and original-owner private browser pairing 5/4. Two exact copies were verified in each of SQLite and Neo4j. The foreign visitor saw zero private rows, both sandbox sessions revoked, and owned runner resources were removed. Sandy (GPT)


Story Protocol passed all four gates in [real shipping-browser CI 47507196209](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47507196209). Pinned shipping API and Web4Site passed native full/subset 3/2 and original-owner private browser pairing 5/4. Two exact copies were verified in each of SQLite and Neo4j. The foreign visitor saw zero private rows, both sandbox sessions revoked, and owned runner resources were removed. Candidate WEB4 source `5577932f1ad1c7ab39d9accbb78f2f7bc5278e65` packages the Core tariff correction. Sandy (GPT)


Chainlink passed all four gates in [real shipping-browser CI 47507470554](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47507470554). Pinned shipping API and Web4Site passed native full/subset 3/2 and original-owner private browser pairing 5/4. Two exact copies were verified in each of SQLite and Neo4j. The foreign visitor saw zero private rows, both sandbox sessions revoked, and owned runner resources were removed. The independent fixture uses an anonymous Ethereum endpoint that supports both the pinned genesis read and finalized-block calls. Sandy (GPT)


Bittensor passed all four gates in [real shipping-browser CI 47508369144](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47508369144). Pinned shipping API and Web4Site passed native full/subset 3/2 and original-owner private browser pairing 5/4. Two exact copies were verified in each of SQLite and Neo4j. The foreign visitor saw zero private rows, both sandbox sessions revoked, and owned runner resources were removed. The owned CI tunnel lifetime accommodates the reader's one-request-per-second rate limit. Sandy (GPT)


Miden, Espresso and Axelar passed [real CI 47508257435](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47508257435). EigenLayer and Fhenix passed [real CI 47508257275](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47508257275). Ritual passed [real CI 47508257536](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47508257536). Pinned shipping API and Web4Site passed native full/subset 3/2 and original-owner private browser pairing 5/4. Two exact copies were verified in each of SQLite and Neo4j. The foreign visitor saw zero private rows, both sandbox sessions revoked, and owned runner resources were removed. All six were verified on the pinned fixed-reader API source `e9e284bc9e07508fc752151edb06203eacfedec7`. Sandy (GPT)


LayerZero V2 and Stargate passed [real CI 47508766585](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47508766585). deBridge passed [real CI 47508897492](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47508897492). Pinned shipping API and Web4Site passed native full/subset 3/2 and original-owner private browser pairing 5/4. Two exact copies were verified in each of SQLite and Neo4j. The foreign visitor saw zero private rows, both sandbox sessions revoked, and owned runner resources were removed. Sandy (GPT)


Connext passed all four gates in [real shipping-browser CI 47509095503](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47509095503). Pinned shipping API and Web4Site passed native full/subset 3/2 and original-owner private browser pairing 5/4. Two exact copies were verified in each of SQLite and Neo4j. The foreign visitor saw zero private rows, both sandbox sessions revoked, and owned runner resources were removed. Sandy (GPT)


Synapse passed all four gates in [real shipping-browser CI 47509461925](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47509461925). Pinned shipping API and Web4Site passed native full/subset 3/2 and original-owner private browser pairing 5/4. Two exact copies were verified in each of SQLite and Neo4j. The foreign visitor saw zero private rows, both sandbox sessions revoked, and owned runner resources were removed. Sandy (GPT)


NATS JetStream passed all four gates in [real shipping-browser CI 47510057872](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47510057872). Pinned shipping API and Web4Site passed native full/subset 3/2 and original-owner private browser pairing 5/4. Two exact copies were verified in each of SQLite and Neo4j. The foreign visitor saw zero private rows, both sandbox sessions revoked, and owned runner resources were removed. The owned TLS daemon used the native seed bundle and the exact three public GUID grants. Sandy (GPT)

- 2026-12-06 UTC — [LocalFileOASIS CI 47623110712](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47623110712) qualified the shipping API and browser on an owned filesystem volume. Native results were 3/2, original-owner private paired results were 5/4, and SQLite and Neo4j each held two exact copies. An unrelated visitor saw zero private rows. Both sessions were revoked, and CI removed the owned volume and containers. Track 9 remains **187/226** because LocalFile is in the original baseline. Sandy (GPT)

- 2026-12-06 UTC — [GoogleCloudOASIS CI 47626476821](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47626476821) and [AzureStorageOASIS CI 47626479708](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47626479708) passed the shipping API and native browser at 3/2, original-owner private pairing at 5/4, and two exact copies in both SQLite and Neo4j. The native sources returned fixed public Landsat generations and fixed Microsoft Azure Open Datasets blob properties. Both CI runs confirmed zero foreign private rows, session revocation, clean proxy shutdown and complete cleanup. Both identities are in the original baseline, so the verified roster remains **194/226**. Sandy (GPT)

- 2026-12-06 UTC — [SuiOASIS CI 47631066894](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47631066894) passed the native API and browser at 3/2, original-owner private pairing at 5/4, and two exact replicas each on SQLite and Neo4j. The bounded mainnet GraphQL profile read the three fixed Sui object IDs. The unrelated visitor saw zero private rows, both sessions were revoked, and the single approved proxy connection and owned resources were cleaned up. Sui is in the original baseline, so Track 9 remains **194/226**. Sandy (GPT)

- 2026-12-06 UTC — [Reservoir integrated shipping CI 47633883553](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47633883553) passed on API `e6ff2aa85b` and Web4Site `2136ce006e`. The owned native indexer returned 3/2, the original owner paired private copies at 5/4, SQLite and Neo4j each matched two exact copies, and an unrelated visitor saw zero private rows. Both sessions revoked and cleanup passed. Track 9 remains **194/226**. Sandy (GPT)

- **195/226 named inventory providers.** [XataOASIS CI 47636945825](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47636945825) passed the shipping API and native browser at 3/2, original-owner private pairing at 5/4, and two exact replicas each in SQLite and Neo4j. The owned first-party platform created the teaching branch and the API used its verified TLS gateway and restricted reader. The unrelated visitor saw zero private rows, both sessions were revoked, and teardown checks passed. [Native Xata SQL CI 47633637712](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47633637712) independently verified password rotation, exact native reads, denied writes and owner-only table isolation. Sandy (GPT)

- 2026-12-06 UTC — [Integrated Xata CI 47639388399](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47639388399) and [integrated Reservoir CI 47640096829](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47640096829) passed on exact API `855be972e7` and Web4Site `2136ce006e`. Each verified three rows through the backend SQL endpoint and confirmed the same provider was listed in Ask. Both passed native API and browser 3/2, original-owner private pairing 5/4, exact SQLite and Neo4j replicas 2/2, zero foreign rows, session revocation and owned-resource cleanup. [Embedded SQL and Ask CI 47636245415](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47636245415) passed all three required cases. Track 9 is **195/226**. Sandy (GPT)

## Live routing and query follow-up

[Owned browser CI 49177536847](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49177536847) verified MongoDB, Neo4j and SQLite on WEB4 image source `a9032d1c3a` and Web4Site `7eb1372ba0`. The original owner saw nine typed CQL copies across three records and six across the two-record subset. A SQL query entered in the browser matched the backend SQL response with one exact copy per store. The independent visitor saw zero private SQL and typed CQL rows. Both sessions were revoked and the owned containers, network and database volumes were removed. Sandy (GPT)

The [prepared-copy run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49176859833) showed HyperDrive selected SQLite and exhausted its eligible fallback providers on the Free runtime policy. The [isolated API build](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49177845113) tests the fix that limits the demo cohort to verified, time-limited sandbox accounts and point reads. Sandy (GPT)

[Owned browser CI 49177739050](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49177739050) returned the exact LocalFile row and the actual Reservoir token from one shared, configured GUID. Typed CQL and SQL entered in the browser each showed two copies with their actual source identities. Sandy (GPT)

[Owned core routing CI 49180327464](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49180327464) verified native replica delivery, failover with each store offline in turn, isolated visitor faults, and one successful round-robin read from each of MongoDB, Neo4j and SQLite. WEB4 `807a0fddf6` and Web4Site `7eb1372ba0`. Sandy (GPT)

[LocalFile CI 49180329960](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49180329960) and [Reservoir CI 49180340717](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49180340717) exercised the same three routing behaviours on each source’s original-owner private copy. The three sandbox storage providers served those copies. Sandy (GPT)

Native LocalFile routing as a writable storage target needs a durable conditional replica apply contract and ordinary storage tariff support. The original-owner prepared-copy browser journey is verified. Native SQL Server routing passed in the owned four-store cohort. Focused real WEB6 Ask passed on both the core-store and mixed-native scopes. Sandy (GPT)

Original-owner snapshots from CouchDB, PostgreSQL and CockroachDB passed in their separate jobs in the [database routing batch](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49181494147). The restored real SurrealDB seed then passed [49183275957](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49183275957). Each receipt proves actual replica delivery, failover and round-robin reads on the three sandbox storage providers. Sandy (GPT)

Redis and ValKey passed [49181762669](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49181762669). Elasticsearch, Typesense and Meilisearch each passed their own jobs in [49183279572](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49183279572). Native ActivityPub reply counts were preserved through an exact private snapshot, federation and routing in [49183721765](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49183721765). Sandy (GPT)

Development `417d86e11e` integrated the verified routing and query changes and Railway reported a successful WEB4 deploy. Web4Site `7eb1372ba0` shipped the visible balancing and prepared-copy controls to the [public sandbox](https://web4.oasisomniverse.one/web4-sandbox.html). The accepted lossless ActivityPub snapshot fix from Web4Site `2d501c6756` is publicly served. The static public page verification used no database requests. Track 9 is **196/226** under its historical provider gate. Sandy (GPT)

[Owned SQL Server browser CI 49183949973](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49183949973) verified real replica writes to SQL Server, MongoDB, Neo4j and SQLite, failover with each store offline in turn, and one round-robin read served by each store. The four-store test used WEB4 `30f3da0130` and Web4Site `eb113a1038`. The host still supplies the cohort and explicit tariffs for its configured stores. Sandy (GPT)

The expanded browser routing evidence covers **181 provider identities**. Verified routing covers **176/226** providers in the historical roster plus 5 additional identities. Six providers were used as native writable targets and 175 provided original-owner snapshots. Historical end-to-end qualification is **196/226**. Sandy (GPT)

Verified typed CQL covers **190/226** providers in the historical roster, browser SQL **95/226**, and real WEB6 Ask **17/226**. **17/226** have original qualification and receipts for all four additional browser categories. Four of those providers have native browser routing evidence. Thirteen have browser routing evidence for an original-owner private snapshot. A complete same-record browser journey is verified for **3/226** providers. The [original-owner handoff CI receipt](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49259532379/job/151549714816) covers MongoDB, Neo4j and SQLite and the same routed private record across all three query modes. Sandy (GPT)

[Real WEB6 Ask browser CI 49193338656](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49193338656) drafted an exact GUID lookup across MongoDB, Neo4j and SQLite and returned one exact copy per store. The owned WEB6 service used the pinned Ollama model. The focused canonical prompt used 150 tokens in the warm-up request. Sandy (GPT)

[Real WEB6 Ask browser CI 49192584865](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49192584865) drafted a focused GUID query across the native LocalFile and Reservoir sources and returned both exact original records. The warm-up used 136 canonical prompt tokens with the same pinned WEB6/Ollama configuration as the core-store proof. Sandy (GPT)


The [owned native accounting CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49779343484) passed for the guest subscription and holon ledger. The refreshed branch adds provider activation before outbox readiness and real CQL claim coverage; it awaits CI. The existing non-guest billing repository still initializes direct Mongo collections inside its configured database. Its broader billing migration remains outstanding; the new guest accounting and outbox records use holons. Sandy (GPT)

### Native-import shop demo database

The sandbox DNA builder configures the separate MongoDB database `SANDBOX_NATIVE_APPS`. The existing authenticated `POST /api/sandbox/native-demo` bootstrap explicitly requires a database different from the sandbox holon database and writes the synthetic `customers`, `products` and `orders` collections directly through MongoDB. This is distinct from the owned CI accounting and outbox fixtures. The browser candidate replaces this bootstrap with the owner-scoped holon-backed teaching catalogue. Its browser acceptance remains pending. Sandy (GPT)

### SQL Server private browser continuation

The [integrated Web4Site candidate](https://github.com/NextGenSoftwareUK/Web4Site/commit/03bf597db96fcb12d2ba34f411e8689c0e3185fe) is ready for browser verification once the fixture is compliant. The focused runner now reads the avatar database name from DNA and uses its existing isolated runner connection. SQL Server routing now requires a configured existing provider in protected DNA before the runner starts its engines. See the [SQL Server fixture owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#existing-sql-server-fixture-for-the-four-store-private-browser-journey). The separate native SQL reader fixture still provisions its own SQL Server database, and the four-store runner still has separate MongoDB subscription accounting and outbox databases. The direct MongoDB probes belong to other scenarios in the same runner, including DynamoDB pricing and OPORTAL GraphQL billing. The Stage 1 Ask run still needs a WEB6 image whose metered usage path persists its outbox through the existing holon managers. The pinned WEB6 image wires its usage ledger when metering is enabled, and the current Ask helper supplies a separate outbox database. Sandy (GPT)

- Import Your Data — demo-shop image build passed, browser journey pending. [CI 49740945124](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49740945124). Sandy (GPT)

The four-store browser test verifies operation acknowledgements through the WEB4 API. Demo avatars already use `AvatarManager`. The issued CQL entitlement still uses `ISandboxSubscriptionStore`, registered to `MongoSubscriptionUsageRepository` in WEB4 Startup. The browser also requires a durable `X-OASIS-Operation-Id` receipt, so disabling metering leaves the current qualification contract unverified. Use the approved DNA configuration and public manager-backed APIs for setup and assertions before dispatching this journey. The [current four-store candidate](https://github.com/NextGenSoftwareUK/OASIS/commit/0da2654a4d8b3633614d8b77fca78e7ddec239d5) checks the same exact ID through typed CQL, SQL and real WEB6 Ask and verifies that a second session is denied. Edge verified that cancelling a streaming HTTP read closes the connection. The provider run is pending. Sandy (GPT)

### Litestream bound replica storage

The pending [Litestream bound-replica branch](https://github.com/NextGenSoftwareUK/OASIS/commit/7a96384ebf3ff966ad78fb62c71364d992777b92) writes lineage, storage identity and receipts directly to three SQLite side tables: `oasis_replica_heads`, `oasis_replica_storage_identity` and `oasis_replica_receipts`. Work on this persistence path is on hold for the holon migration. Restored replicas still need to prove that the original private holon, its lineage and the matching receipt survive together. Sandy (GPT)

### RavenDB and Upstash bound replica storage

The pending [RavenDB candidate](https://github.com/NextGenSoftwareUK/OASIS/commit/adf97fa2e5d0ba2ec02fa9b5ee9889ff48a7dc54) writes binding, lineage and receipt records as native documents under `OasisReplicaBindings/`, `OasisReplicaHeads/` and `OasisReplicaReceipts/`. The pending [Upstash candidate](https://github.com/NextGenSoftwareUK/OASIS/commit/589be42c08a01bd213d3f272fce866326e028af2) writes equivalent native keys under `replica/store-identity`, `replica/head/` and `replica/receipt/` within its existing key prefix. These metadata writes are outside the holon model. Hold work on both persistence paths for the holon migration. The replacement must retain the existing atomicity and match the original owner, exact source, revision and operation receipt on replay. Sandy (GPT)

### Routing evidence by provider role

Of the 176 roster identities with a visible browser routing receipt, 6 used the named provider as an actual routing target and 170 routed an original-owner snapshot through sandbox stores. MongoDBOASIS, Neo4jOASIS, SQLLiteDBOASIS, SQLServerDBOASIS, OracleDBOASIS and DynamoDBOASIS are the six native routing targets. Four of the six also have separate SQL and Ask receipts. The same-record owner-private journey remains verified for MongoDBOASIS, Neo4jOASIS and SQLLiteDBOASIS only. Sandy (GPT) [Provider-level receipts](GPT_SANDBOX_TRACK_9_ROUTING_COVERAGE.md)

## Remaining 30 Track 9 provider qualifications

The published historical scope is **196/226 verified**. These 30 entries have named prerequisites. New provider credit requires the exact owned CI evidence recorded in the Sandy ledger. Sandy (GPT)

| Provider | Qualification prerequisite |
| --- | --- |
| `PrivyOASIS` | Dedicated test app and three synthetic identity IDs. Configure `PRIVY_TEST_APP_ID` and `PRIVY_TEST_APP_SECRET` in protected Actions secrets. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#privy-test-app-2026-12-07---create-a-privy-test-app-provider-completeness-atlas-claude). Sandy (GPT) |
| `PrivyServerWalletsOASIS` | Approve read access in the same test app and identify three owned test wallets. Use the same Privy Actions secrets. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#privy-test-app-2026-12-07---create-a-privy-test-app-provider-completeness-atlas-claude). Sandy (GPT) |
| `MoralisOASIS` | Provide a test project with Data API entitlement and an approved Ethereum teaching catalogue. Configure `MORALIS_API_KEY` in Actions. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#authorized-native-analytics-and-privy-teaching-access-for-web4-cql). Sandy (GPT) |
| `MoralisStreamsOASIS` | Provide an isolated Moralis project with identified teaching streams and a key authorized to read them. Configure `MORALIS_API_KEY` in Actions if it covers both scopes. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#authorized-native-analytics-and-privy-teaching-access-for-web4-cql). Sandy (GPT) |
| `BigQueryOASIS` | Approve a Google Cloud project, teaching dataset, and identity with table read and query-job permissions. A free BigQuery sandbox can cover the bounded read scope. Configure `BIGQUERY_CI_PROJECT_ID`, `BIGQUERY_CI_DATASET`, and `BIGQUERY_CI_SERVICE_ACCOUNT_JSON`. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#bigquery-and-redshift-teaching-readers). Sandy (GPT) |
| `RedshiftOASIS` | Approve a test warehouse or workgroup and a certificate-verified role with SELECT on the teaching table. Configure `REDSHIFT_CI_CONNECTION_STRING`. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#bigquery-and-redshift-teaching-readers). Sandy (GPT) |
| `SnowflakeOASIS` | Identify a test account, warehouse, database and schema. Approve USAGE and teaching-table SELECT for a reader. Configure `SNOWFLAKE_CI_CONNECTION_STRING`. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#snowflake-teaching-reader). Sandy (GPT) |
| `DatabricksOASIS` | Approve a workspace and SQL warehouse. Identify the catalog and schema and grant an identity warehouse use and teaching-table SELECT. Configure `DATABRICKS_CI_WORKSPACE_URL`, `DATABRICKS_CI_WAREHOUSE_ID`, and `DATABRICKS_CI_TOKEN`. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#databricks-teaching-source). Sandy (GPT) |
| `MotherDuckOASIS` | [Native CI 49282962892](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49282962892) passed a historical temporary Lite test on three managed rows. Continuing browser qualification requires an existing approved teaching database in `CQL_MOTHERDUCK_QUERY_DATABASE`, a public probe GUID in `CQL_MOTHERDUCK_QUERY_PROBE_ID`, three reviewed public GUIDs for CI, and protected `CQL_MOTHERDUCK_QUERY_READER_TOKEN`. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#hosted-only-providers-accounts-needed-for-native-storage-tests-cloud-hyperdrive-a-2026-11-25). Sandy (GPT) |
| `ZillizOASIS` | Identify the managed cluster’s HTTPS serving origin and three reviewed public GUIDs in its default database’s `oasis_holons` collection. Store the collection reader key in protected `CQL_ZILLIZ_QUERY_READER_TOKEN`. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#zilliz-cloud-teaching-reader). Sandy (GPT) |
| `NileOASIS` | Approve an owned managed workspace and a dedicated database role with SELECT on the teaching table. Put the restricted ADO.NET DSN in protected `CQL_NILE_QUERY_CONNECTION_STRING` with `SSL Mode=VerifyFull`. The official local fixture rejected SQL role creation. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#nile-restricted-database-credentials-for-web4-cql). Sandy (GPT) |
| `VercelKVOASIS` | Identify the original teaching store migrated to Upstash, its HTTPS endpoint and read-only token `CQL_VERCEL_KV_QUERY_READER_TOKEN`. If the store is unavailable, decide the historical roster treatment. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#migrated-vercel-kv-teaching-store-access---2026-11-06). Sandy (GPT) |
| `GoogleMapsOASIS` | Approve a billing project and a key restricted to Routes, Places API (New) and Geocoding. Configure `OASIS_GOOGLE_ROUTES_API_KEY`. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#google-maps-and-here-api-keys-for-the-map-providers). Sandy (GPT) |
| `HEREMapsOASIS` | Approve a HERE test app key with Routing v8 and Geocoding & Search v1. Configure `OASIS_HERE_ROUTING_API_KEY`. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#google-maps-and-here-api-keys-for-the-map-providers). Sandy (GPT) |
| `MapboxOASIS` | The official Basic v8 export matched the reviewed SHA-256. The backend compiler accepted one bounded query covering all three exact layer IDs, and the tariff-enabled WEB4 image built in [CI 49345233330](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49345233330). The pinned .NET query source activated on that archive, returned all three public layers with the configured owner, and rejected unreviewed IDs and tampered export bytes. The owned private browser, replica, routing and real Ask checks still need the compliant fixture. The staged browser test uses Mapbox as the native read source. It compares exact private copies and exercises live HyperDrive routing on the sandbox storage cohort (MongoDB, SQLite and Neo4j). The Mapbox style archive is a read-only source. The hosted Styles API demo still requires an approved `styles:read` token for Streets, Light and Outdoors. Configure `OASIS_MAPBOX_ACCESS_TOKEN`. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#authorized-mapbox-teaching-styles-for-web4-cql). The merged browser candidate now contains the reviewed bounded reader and tariff; [native CQL and SQL CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/50597833120) pending. Sandy (GPT) |
| `InfuraOASIS` | [Native typed CQL and SQL CI passed](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49488150180) on three finalized public headers. Browser, owner-private replicas and real Ask remain open. For dedicated hosted access, approve an Ethereum mainnet read project with its key and API secret. Configure `CQL_INFURA_API_KEY` and `CQL_INFURA_API_SECRET`. The retired Infura IPFS surface requires a separate scope decision if retained. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#infura-native-web4-cql-access-after-the-ipfs-sunset). Sandy (GPT) |
| `CovalentOASIS` | Approve a GoldRush Foundational API test key for the native Ethereum catalogue. Configure `COVALENT_API_KEY`. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#authorized-native-analytics-and-privy-teaching-access-for-web4-cql). Sandy (GPT) |
| `DuneAnalyticsOASIS` | Approve a test key and the saved query IDs whose results may be read. Configure `DUNE_API_KEY`. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#authorized-native-analytics-and-privy-teaching-access-for-web4-cql). Sandy (GPT) |
| `NansenOASIS` | Provide a native API key with read entitlement and an approved request allocation. Configure `NANSEN_API_KEY`. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#authorized-native-analytics-and-privy-teaching-access-for-web4-cql). Sandy (GPT) |
| `ZapperOASIS` | Retired in PR 554. A historical roster decision or explicitly authorized successor is required. The earlier key request is closed. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#zapper-studio-base-token-pricing-access-for-web4-cql). Sandy (GPT) |
| `GaladrielOASIS` | Retired in PR 554. Qualification would require an approved archival chain source and checkpoint or an explicit roster decision. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#galadriel-devnet-native-state-for-web4-cql). Sandy (GPT) |
| `OrionProtocolOASIS` | [Native typed CQL and SQL CI passed](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49487922710) on three finalized Orion Exchange settlements. Browser, owner-private replicas and real Ask remain open. The separate market-data demo still requires a maintained Orion or Lumia Stream endpoint and three approved public pairs. The previously reviewed endpoint did not provide usable reads. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#orion-protocol-market-data-endpoint-for-web4-cql). Sandy (GPT) |
| `HostedOASISSync` | Identify the intended separately registered source, or authorize the exact ONET sync host, backing store and durable peer binding for this roster identity. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#hostedoasissync-identity-in-the-historical-web4-cql-roster). Sandy (GPT) |
| `HoloWebOASIS` | Identify the service and repository or deployment for this separate historical identity, or explicitly correct the roster. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#holoweboasis-roster-identity-for-web4-cql). Sandy (GPT) |
| `CargoOASIS` | Identify a maintained first-party Cargo API and authorized NFT teaching catalogue. The historical Cargo API and docs hosts failed DNS resolution. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#cargo-native-nft-catalogue-for-web4-cql). Sandy (GPT) |
| `NianticLightshipOASIS` | Specify the intended Niantic Spatial API and approved teaching project, or decide how to retain the legacy Maps identity. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#legacy-niantic-lightship-maps-identity-for-web4-cql). Sandy (GPT) |
| `OpenZeppelinDefenderOASIS` | Hosted Defender is retired. Identify the approved successor and scope for this identity or record its historical roster disposition. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#retired-openzeppelin-defender-in-the-historical-web4-cql-roster). Sandy (GPT) |
| `ReadyPlayerMeOASIS` | The original API is unavailable. Decide whether to retain the historical slot, retire it, or authorize a named replacement. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#readyplayerme-closed-2026-12-05---ready-player-me-shut-down-retire-or-re-point-readyplayermeoasis-provider-completeness-atlas-claude). Sandy (GPT) |
| `WRLD3DOASIS` | The original map service is unavailable. Decide whether to retain it as unavailable or remove the roster entry. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#wrld-3d-is-gone-decide-the-wrld3d-provider-and-check-the-our-world-map). Sandy (GPT) |
| `PLANOASIS` | The keep-as-is decision is recorded. A working backend and authoritative API contract would be needed to qualify the historical entry. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#planoasis-retire-or-rewrite-2026-12-05---decide-whether-to-retire-planoasis-provider-completeness-atlas-claude). Sandy (GPT) |
