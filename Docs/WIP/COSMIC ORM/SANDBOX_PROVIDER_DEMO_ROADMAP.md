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
   [provider inventory](CQL_ALL_PROVIDER_MVP_INVENTORY.md). Current track evidence covers 195/226.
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

Hedera, EOSIO, and TON passed native-provider HTTP checks in GitHub Actions with native 3/2 and private paired 5/4. The tests use real provider endpoints and MongoDB, with controlled identities and mocked usage admission. Shipping sandbox acceptance remains open. ActivityPub also passed its isolated teaching-host HTTP pairing with three public Mastodon rows, two private MongoDB rows, and exact fixture cleanup. IPFS passed its isolated teaching-host HTTP test with three encrypted Kubo rows, two private MongoDB rows, and exact fixture cleanup. SOLID passed isolated teaching-host pairing with three private Pod rows, two private MongoDB rows, and exact fixture cleanup. Original-owner private paired-browser verification remains open for SOLID, IPFS, and ActivityPub. EOSIO and TON passed the shipping sandbox with real public native queries (3/2), original-owner private browser pairing (5/4), two exact copies on each replica, and zero foreign private rows. Both new provider identities advanced the track to **64/226**. [Real shipping-browser CI 47488339206](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47488339206). Telos and Stellar then passed the same gates and raised the count to **66/226**. [Real shipping-browser CI 47491266547](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47491266547). Hedera, Algorand and Bitcoin completed the same shipping browser and replica gates, bringing verified progress to **69/226**. [Real shipping-browser CI 47492167478](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47492167478). Arweave, Zcash and Radix passed the same exact-owner gates and advanced the count to **72/226**. [Real shipping-browser CI 47492535069](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47492535069). Cardano, Starknet and MultiversX passed all four gates, raising verified progress to **75/226**. [Real shipping-browser CI 47494046878](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47494046878). [Track 9 ledger](GPT_SANDBOX_TRACK_9_LEDGER.md). Sandy (GPT)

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

- 2026-12-06 UTC — [GoogleCloudOASIS CI 47626476821](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47626476821) and [AzureStorageOASIS CI 47626479708](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47626479708) passed the shipping API and native browser at 3/2, original-owner private pairing at 5/4, and two exact copies in both SQLite and Neo4j. The native sources returned fixed public Landsat generations and fixed Microsoft Azure Open Datasets blob properties. Both CI runs confirmed zero foreign private rows, session revocation, clean proxy shutdown and complete cleanup. Both identities are in the original baseline, so the verified roster remains **193/226**. Sandy (GPT)

- 2026-12-06 UTC — [SuiOASIS CI 47631066894](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47631066894) passed the native API and browser at 3/2, original-owner private pairing at 5/4, and two exact replicas each on SQLite and Neo4j. The bounded mainnet GraphQL profile read the three fixed Sui object IDs. The unrelated visitor saw zero private rows, both sessions were revoked, and the single approved proxy connection and owned resources were cleaned up. Sui is in the original baseline, so Track 9 remains **194/226**. Sandy (GPT)

- 2026-12-06 UTC — [Reservoir integrated shipping CI 47633883553](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47633883553) passed on API `e6ff2aa85b` and Web4Site `2136ce006e`. The owned native indexer returned 3/2, the original owner paired private copies at 5/4, SQLite and Neo4j each matched two exact copies, and an unrelated visitor saw zero private rows. Both sessions revoked and cleanup passed. Track 9 remains **194/226**. Sandy (GPT)

- **195/226 named inventory providers.** [XataOASIS CI 47636945825](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47636945825) passed the shipping API and native browser at 3/2, original-owner private pairing at 5/4, and two exact replicas each in SQLite and Neo4j. The owned first-party platform created the teaching branch and the API used its verified TLS gateway and restricted reader. The unrelated visitor saw zero private rows, both sessions were revoked, and teardown checks passed. [Native Xata SQL CI 47633637712](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47633637712) independently verified password rotation, exact native reads, denied writes and owner-only table isolation. Sandy (GPT)

- 2026-12-06 UTC — [Integrated Xata CI 47639388399](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47639388399) and [integrated Reservoir CI 47640096829](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47640096829) passed on exact API `855be972e7` and Web4Site `2136ce006e`. Each verified three rows through the backend SQL endpoint and confirmed the same provider was listed in Ask. Both passed native API and browser 3/2, original-owner private pairing 5/4, exact SQLite and Neo4j replicas 2/2, zero foreign rows, session revocation and owned-resource cleanup. [Embedded SQL and Ask CI 47636245415](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47636245415) passed all three required cases. Track 9 is **195/226**. Sandy (GPT)
