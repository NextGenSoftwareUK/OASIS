# OASIS Master Roadmap and Progress Tracker

This is the one place to track every open track of work toward the full OASIS end-to-end demo. Progress is always written as done/total. Each session updates its own rows whenever it pushes. The detailed matrices are in the linked documents.

Last updated: 2026-12-02

## Tracks

| # | Track | Owner session | Progress | Detail document |
|---|---|---|---|---|
| 1 | COSMIC parity, core matrix | COSMIC | 168/168 (done 2026-12-01) | `Docs/WIP/COSMIC ORM/CQL_COMPLETION_ROADMAP.md` |
| 2 | COSMIC extensions | COSMIC | 9/13 (open: X07 KMS account from David; X10 hosted ON HOLD: needs exact-id clean-up proven, no shared provider-health effect from test faults, isolated acceptance green and Neo4j running; nothing needed from David; X10a and X10b not built) | `Docs/WIP/COSMIC ORM/COSMIC_ORM_IMPLEMENTATION_ROADMAP.md` |
| 3 | Phase 2: every parity feature on every provider (native SQL, JSON and AI/free-text search) | COSMIC | Native CQL CI-verified on 201/233 provider projects (SQL and Ask compile to the same CQL; list in NATIVE_CQL_VERIFIED.txt) | `Docs/WIP/COSMIC ORM/PHASE2_PROVIDER_MATRIX.md` |
| 4 | Import and virtual mapping on every provider | Mira (GPT) | Provider inventory 240/240. Caller-supplied native import registration 214/240. Caller-supplied general virtual mapping 214/240. Providers with scoped real-engine evidence 212/240. Cited scope exclusions 17/240. | `Docs/WIP/COSMIC ORM/PHASE2_PROVIDER_MATRIX.md` |
| 5 | HyperDrive per provider: auto failover, replication and load balancing, proven end to end | HyperDrive | 456/558 cells (186 providers x 3 features: 207 providers (OpenZeppelinDefender retired) less 21 non-data-store exclusions listed in HYPERDRIVE_UNPROVEN_PROVIDERS_2026-12-20.md; 456 = the 408 of 5 Dec plus 48 for 16 EVM-delegating providers already passing in the evm-native-storage CI run of 14 Dec; was 408/489, whose 163-provider base was out of date). 5 Dec 2026 (Warp (Claude)): CI on real engines proves 408 cells for 137 providers (6 Dec 2026); every test that calls HyperDrive is now run by a workflow. Not proven: BigQuery (the emulator refuses the provider's MERGE save) and the other hosted-only providers (Algolia, Cloudinary, Databricks, Redshift, Snowflake, Xata, MotherDuck, OCI Object Storage, Pinata, Cloudflare KV, Lens v2, Upstash, Vercel KV, Discord, PLAN: need test accounts, ACTIONS-FOR-DAVID); providers that refuse holon writes, with written reasons (Farcaster, Lens, StoryProtocol, EAS, HoloOASIS.Edge, EdgeSQLite, Loom, Polybase); DuckDB (save-acknowledgement regression, own task). Table: `Docs/WIP/HyperDrive-Providers/HYPERDRIVE_FEATURE_MATRIX.md` | `Docs/WIP/HyperDrive-Providers/PROVIDER_MATRIX.md` |
| 6 | Provider completeness: every interface method real (real SDK, client or API; no stubs or TODOs) with an end-to-end test | Provider completeness | 12134/12278 done (11750 real + 384 N/A with official citations; 144 stubs left; 248 providers; static audit of Development, 21 December; the four dead services are retired and leave the total, not progress); e2e tests passed in CI 12/11909 (Flow x4 incl. FLOW send, Connext x4, ChainLink x2, Waku SaveHolons on nwaku, ThreeFold zdb backend round trip on 0-db) | `Docs/Devs/Provider-Completeness-Matrix.md` |
| 7 | TestHarness full pass | TestHarness | 121/145 | TestHarness work log |
| 9 | WEB4 CQL sandbox: every provider end to end (API, browser, original-owner private paired browser, replica) | Sandy (GPT) | 196/226 historically qualified. Expanded browser routing verified for 176/226 historical providers and 5 additional provider identities. Of the 176, 6 used the named provider as a routing target and 170 routed original-owner copies on sandbox stores. The historical roster has 190/226 typed CQL, 95/226 browser SQL and 17/226 real WEB6 Ask proofs. 17/226 have receipts across all browser categories, including 4/226 with native routing and 13/226 with routing on private snapshots. The complete same-record browser journey is verified for 3/226. [Live routing and query verification](WIP/COSMIC%20ORM/GPT_SANDBOX_TRACK_9_ROUTING_COVERAGE.md) | `Docs/WIP/COSMIC ORM/SANDBOX_PROVIDER_DEMO_ROADMAP.md` WEB4 browser acceptance is 0/6 screens. [Screen checklist](#track-9-web4-sandbox-ui-checklist). |
| 10 | WEB6 sandbox end-to-end audit and fixes across every screen and action in three sizes and three engines | Sage (GPT) | 73/75 desktop actions verified, 33/33 local Chromium layout checks, 0/11 screens fully accepted, 0/79 acceptance checks | [WEB6 sandbox E2E work log](WIP/Web6Sandbox/WEB6_SANDBOX_E2E_WORK_LOG.md) |
| 8 | Dependency security alerts | done | 570/592 (the rest are Dependabot dismissals for David) | GitHub Dependabot |
| 11 | STARNET store end-to-end audit and fixes | Lumen (GPT) | 0/78 screens, 0/572 action checks | [STARNET store E2E work log](WIP/STARNET/STARNET_STORE_E2E_WORK_LOG.md), [Previous desktop main 197/197](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/52043679290/job/160918114337), [Resend passed](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/52046898992), [Stripe Sandbox passed](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/52046901431), [Hedera passed, Pinata gateway 403](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/52046896618), [Chrome push passed](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/52046904376), [OAPP registration build passed](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/51967334863), [Integrated build](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/52040093072) passed, [Desktop and native rerun](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/52046896618) on 56e9f6b and e71be1d passed 196/197 desktop cases and 440/440 API checks, 75/78 functional after runtime dialog timeout, [nine-project matrix](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/52047008141) in progress |

### Track 11 screen checklist

Count a screen after all its actions, wait states, layout, accessibility and visual baselines pass on all nine CI projects and the screen appears in the approved gallery.

- [ ] Store and My Creations (0/2)
- [ ] Catalogue lists and detail screens (0/42)
- [ ] OAPP and Quest builders, including Quest edit (0/3)
- [ ] NFT minting (0/1)
- [ ] Avatar sign-in and signup (0/2)
- [ ] Subscription plans and confirmation (0/2)
- [ ] Messaging, Competition, Settings, STAR CLI and Help & contact (0/5)
- [ ] OPORTAL handoff screens (0/20)
- [ ] Page not found (0/1)
| 12 | OPORTAL end-to-end acceptance | Mike (GPT) | 2358/2373 breadth actions, 19/24 release items, 0/59 approved screens | [OPORTAL roadmap](WIP/OPORTAL/OPORTAL_ROADMAP.md) |
| 13 | OCHAIN: holon hash-chain (Merkle DAG) and anchoring to public chains, stages 1-2 | Olly (Claude) | 0/2 stages (started 23 December; design settled, stage 1 in progress on `work/ochain`) | [OCHAIN design](Devs/OCHAIN_DESIGN.md), [work log](WIP/OCHAIN/OCHAIN_WORK_LOG.md), [prompt](WIP/OCHAIN/TRACK_13_OCHAIN_PROMPT.md) |

### OPORTAL screen acceptance

Count a screen after all its actions and pending states pass against real dev services, the layout and axe checks pass in all nine browser and viewport combinations, and it appears in the approved repo gallery.

- [ ] Standalone pages and training pages — **0/11 screens**.
- [ ] Portal shell, dashboard, notifications and both menus — **0/5 screens**.
- [ ] Beam In, Sign Up, Forgot and Reset popups — **0/4 screens**.
- [ ] Feature popups — **0/39 screens**.

[Shared gallery index](WIP/Testing/UI_GALLERIES.md)

## Blocked on David

The master list is `Docs/WIP/Release and Status/ACTIONS-FOR-DAVID.md`. Every session adds its blocked items there; the summary below points to it.

Each session adds the exact item here: which account, key or decision, and what it unblocks.

- Harness test accounts (about 29 tests): list kept by TestHarness
- Schema steps (copy-ready commands already given)
- Dependabot dismissals (22)
- DNS CNAMEs
- npm publish of the SDKs and MCP server
- AI allowance for the dev WEB6 Ask mode
- Optional: the GitHub environment Railway tokens for the gated release workflow

## Rules for updating

- Write progress only as done/total, and set a real total as soon as it is known.
- Update your row and its detail document in the same push as the work.
- Docs go on both Development and master.


## Master provider list

There are **240 provider projects** in `Providers/` on Development (each `NextGenSoftware.OASIS.API.Providers.*.csproj`, test projects excluded). This is the one total every track is measured against. The older 234 and 248 figures are out of date.

Each track covers a different part of this list, which is why their totals differ:

| Track | Unit counted | Providers covered (of 240) | Gap |
|---|---|---|---|
| 3. COSMIC native CQL (201/233) | providers | 233 storage providers (240 listed in `PHASE2_PROVIDER_MATRIX.md`, less EdgeSQLite and HoloOASIS.Edge, which are not storage providers, and 5 confirmed retired: ReadyPlayerMe, Zapper, Reservoir, OpenZeppelinDefender, ProviderName; 8 more may follow) | none (denominator corrected on 2026-12-08) |
| 4. Native import and virtual mapping (212/240) | provider projects | 212 with [accepted scoped evidence](WIP/COSMIC%20ORM/GPT_TRACK4_IMPORT_VIRTUAL_MAPPING_LEDGER.md#scope-evidence-by-provider-project), 17 with cited exclusions | 11 applicable projects await remaining evidence |
| 5. HyperDrive (456/558) | providers × 3 features | 122 named in `CURRENT_STATUS.md` (the matrix counts 163) | 77–118 providers not yet in the matrix |
| 6. Provider completeness (12134/12278) | interface methods | 238 | 2 |
| 7. TestHarness (121/145) | harness projects | 240: 168 with a harness before 2026-12-04, 15 harnesses added that day, 55 left out with a written reason, 2 waiting on accounts (ledger: Providers with no harness project) | none; the applicable total grows when the new harnesses land |

Rule: every track must cover all 240 providers. Each provider gets either a row, or an exclusion with a reason (for example "not a storage provider, so no HyperDrive replication"). Owners: correct your denominator to 240, or state your exclusions, when you resume.

The table below says whether each provider appears in each track's detail document. It was generated by name match on 2026-12-02, so treat "no" as "check this provider", not as proof.

| Provider project | COSMIC CQL | HyperDrive | Completeness | TestHarness |
|---|---|---|---|---|
| AWSOASIS | yes | yes | yes | yes |
| AWSS3OASIS | yes | yes | yes | **no** |
| AbstractOASIS | yes | **no** | yes | yes |
| ActivityPubOASIS | yes | **no** | yes | yes |
| AkashOASIS | yes | yes | yes | yes |
| AlchemyOASIS | yes | **no** | yes | yes |
| AlgoliaOASIS | yes | **no** | yes | yes |
| AlgorandOASIS | yes | yes | yes | yes |
| AnkrOASIS | yes | yes | yes | **no** |
| AppwriteOASIS | yes | **no** | yes | yes |
| AptosOASIS | yes | yes | yes | yes |
| ArangoDBOASIS | yes | yes | yes | yes |
| ArbitrumOASIS | yes | **no** | yes | yes |
| ArcadeDBOASIS | yes | yes | yes | yes |
| ArweaveOASIS | yes | **no** | yes | yes |
| AvalancheOASIS | yes | yes | yes | yes |
| AxelarOASIS | yes | **no** | yes | **no** |
| AztecOASIS | yes | yes | yes | yes |
| AzureCosmosDBOASIS | yes | **no** | yes | yes |
| AzureStorageOASIS | yes | **no** | yes | yes |
| BNBChainOASIS | yes | **no** | yes | yes |
| BaseOASIS | yes | yes | yes | yes |
| BasechainOASIS | yes | **no** | yes | yes |
| BerachainOASIS | yes | **no** | yes | yes |
| BiconomyOASIS | yes | **no** | yes | **no** |
| BigQueryOASIS | yes | yes | yes | yes |
| BitcoinOASIS | yes | **no** | yes | yes |
| BittensorOASIS | yes | yes | yes | **no** |
| BlockStackOASIS | yes | yes | yes | yes |
| BlockscoutOASIS | yes | yes | yes | **no** |
| BlueSkyOASIS | yes | **no** | yes | yes |
| CardanoOASIS | yes | yes | yes | yes |
| CargoOASIS | yes | **no** | yes | yes |
| CassandraOASIS | yes | yes | yes | yes |
| CelestiaOASIS | yes | **no** | yes | yes |
| CeramicOASIS | yes | **no** | yes | yes |
| ChainLinkOASIS | yes | **no** | yes | yes |
| ChainflipOASIS | yes | **no** | yes | **no** |
| ChainlinkFunctionsOASIS | yes | **no** | yes | **no** |
| ChromaOASIS | yes | yes | yes | yes |
| CivicOASIS | yes | yes | yes | **no** |
| ClickHouseOASIS | yes | yes | yes | yes |
| CloudflareD1OASIS | yes | **no** | yes | yes |
| CloudflareOASIS | yes | yes | yes | yes |
| CloudinaryOASIS | yes | **no** | yes | yes |
| CockroachDBOASIS | yes | yes | yes | yes |
| ConnextOASIS | yes | yes | yes | **no** |
| ConvexOASIS | yes | yes | yes | yes |
| CosmosBlockChainOASIS | yes | **no** | yes | yes |
| CouchDBOASIS | yes | yes | yes | yes |
| CouchbaseOASIS | yes | yes | yes | yes |
| CovalentOASIS | yes | **no** | yes | **no** |
| DaprOASIS | yes | **no** | yes | **no** |
| DatabricksOASIS | yes | yes | yes | yes |
| DecentralandOASIS | yes | yes | yes | **no** |
| DenoDeployOASIS | yes | **no** | yes | **no** |
| DiscordOASIS | yes | **no** | yes | yes |
| DragonflyOASIS | yes | yes | yes | yes |
| DruidOASIS | yes | yes | yes | yes |
| DuckDBOASIS | yes | yes | yes | yes |
| DuneAnalyticsOASIS | yes | **no** | yes | **no** |
| DynamoDBOASIS | yes | yes | yes | yes |
| EASOASIS | yes | **no** | yes | **no** |
| ENSOASIS | yes | yes | yes | yes |
| ENSOffchainOASIS | yes | **no** | yes | **no** |
| EOSIOOASIS | yes | yes | yes | yes |
| EclipseOASIS | yes | yes | yes | yes |
| EdgeSQLiteOASIS | yes | **no** | yes | **no** |
| EigenLayerOASIS | yes | **no** | yes | **no** |
| ElasticsearchOASIS | yes | yes | yes | yes |
| ElrondOASIS | yes | yes | yes | yes |
| EspressoSystemsOASIS | yes | **no** | yes | **no** |
| EthereumOASIS | yes | **no** | yes | yes |
| FantomOASIS | yes | yes | yes | yes |
| FarcasterOASIS | yes | yes | yes | yes |
| FastlyOASIS | yes | yes | yes | **no** |
| FaunaOASIS | yes | yes | yes | yes |
| FhenixOASIS | yes | **no** | yes | yes |
| FilecoinOASIS | yes | **no** | yes | yes |
| FirebaseOASIS | yes | yes | yes | yes |
| FlowOASIS | yes | yes | yes | **no** |
| FlyIOOASIS | yes | yes | yes | **no** |
| GOMapOASIS | yes | **no** | yes | yes |
| GUNOASIS | yes | **no** | yes | yes |
| GaladrielOASIS | yes | yes | yes | **no** |
| GarnetOASIS | yes | yes | yes | yes |
| GelatoNetworkOASIS | yes | **no** | yes | **no** |
| GitcoinPassportOASIS | yes | **no** | yes | yes |
| GoldskyOASIS | yes | yes | yes | **no** |
| GoogleCloudOASIS | yes | **no** | yes | yes |
| GoogleMapsOASIS | yes | **no** | yes | **no** |
| HEREMapsOASIS | yes | **no** | yes | **no** |
| HashgraphOASIS | yes | yes | yes | yes |
| HoloOASIS | yes | yes | yes | yes |
| HoloOASIS.Desktop | yes | yes | yes | **no** |
| HoloOASIS.Edge | yes | **no** | yes | **no** |
| HoloOASIS.Unity | yes | **no** | yes | **no** |
| HolonymOASIS | yes | yes | yes | **no** |
| HyperlaneOASIS | yes | **no** | yes | **no** |
| IPFSOASIS | yes | yes | yes | yes |
| ImmutableZkEVMOASIS | yes | **no** | yes | yes |
| InfluxDBOASIS | yes | yes | yes | yes |
| InfuraOASIS | yes | **no** | yes | yes |
| IntelOpenVINOOASIS | yes | **no** | yes | **no** |
| KeyDBOASIS | yes | yes | yes | yes |
| LanceDBOASIS | yes | yes | yes | yes |
| LayerZeroOASIS | yes | **no** | yes | yes |
| LayerZeroV2OASIS | yes | **no** | yes | **no** |
| LensOASIS | yes | **no** | yes | yes |
| LensV2OASIS | yes | **no** | yes | yes |
| LineaOASIS | yes | yes | yes | yes |
| LitProtocolOASIS | yes | **no** | yes | yes |
| LitestreamOASIS | yes | yes | yes | yes |
| LivepeerOASIS | yes | **no** | yes | yes |
| LocalFileOASIS | yes | **no** | yes | yes |
| LoomOASIS | yes | yes | yes | yes |
| MapLibreOASIS | yes | yes | yes | **no** |
| MapboxOASIS | yes | **no** | yes | yes |
| MarqoOASIS | yes | **no** | yes | yes |
| MatrixOASIS | yes | yes | yes | yes |
| MeilisearchOASIS | yes | yes | yes | yes |
| MemcachedOASIS | yes | yes | yes | yes |
| MidenOASIS | yes | yes | yes | yes |
| MilvusOASIS | yes | yes | yes | yes |
| MinIOOASIS | yes | yes | yes | yes |
| MonadOASIS | yes | **no** | yes | yes |
| MongoDBOASIS | yes | yes | **no** | yes |
| MoralisOASIS | yes | **no** | yes | yes |
| MoralisStreamsOASIS | yes | **no** | yes | **no** |
| MotherDuckOASIS | yes | **no** | yes | yes |
| NATSJetStreamOASIS | yes | yes | yes | **no** |
| NEAROASIS | yes | yes | yes | yes |
| NansenOASIS | yes | **no** | yes | **no** |
| Neo4jOASIS | yes | yes | yes | yes |
| Neo4jOASIS.Aura | yes | **no** | yes | yes |
| Neo4jOASIS2 | yes | yes | yes | yes |
| NeonOASIS | yes | yes | yes | yes |
| NetlifyBlobsOASIS | yes | **no** | yes | **no** |
| NianticLightshipOASIS | yes | **no** | yes | **no** |
| NileOASIS | yes | yes | yes | **no** |
| NostrOASIS | yes | yes | yes | yes |
| ONION-Protocol | yes | **no** | yes | yes |
| OpenSearchOASIS | yes | yes | yes | yes |
| OpenZeppelinDefenderOASIS | yes | **no** | yes | **no** |
| OptimismOASIS | yes | yes | yes | yes |
| OracleDBOASIS | yes | **no** | yes | yes |
| OracleObjectStorageOASIS | yes | **no** | yes | **no** |
| OrbitDBOASIS | yes | **no** | yes | yes |
| OrionProtocolOASIS | yes | **no** | yes | yes |
| PLANOASIS | yes | yes | yes | yes |
| PgVectorOASIS | yes | yes | yes | yes |
| PimlicoOASIS | yes | **no** | yes | **no** |
| PinataOASIS | yes | **no** | yes | **no** |
| PineconeOASIS | yes | yes | yes | yes |
| PinotOASIS | yes | **no** | yes | yes |
| PlanetScaleOASIS | yes | yes | yes | yes |
| PocketBaseOASIS | yes | yes | yes | yes |
| PolkadotOASIS | yes | yes | yes | yes |
| PolybaseOASIS | yes | **no** | yes | yes |
| PolygonIDOASIS | yes | **no** | yes | **no** |
| PolygonOASIS | yes | yes | yes | yes |
| PostgreSQLOASIS | yes | yes | yes | yes |
| PouchDBOASIS | yes | yes | yes | yes |
| PrivyOASIS | yes | **no** | yes | yes |
| PrivyServerWalletsOASIS | yes | **no** | yes | **no** |
| ProofOfHumanityOASIS | yes | **no** | yes | **no** |
| ProviderNameOASIS | yes | yes | **no** | **no** |
| PushProtocolOASIS | yes | **no** | yes | yes |
| QdrantOASIS | yes | yes | yes | yes |
| QuestDBOASIS | yes | yes | yes | yes |
| QuickNodeOASIS | yes | **no** | yes | **no** |
| RadixOASIS | yes | **no** | yes | yes |
| RavenDBOASIS | yes | yes | yes | yes |
| ReadyPlayerMeOASIS | yes | **no** | yes | **no** |
| ReclaimProtocolOASIS | yes | **no** | yes | **no** |
| RedisOASIS | yes | yes | yes | yes |
| RedshiftOASIS | yes | yes | yes | yes |
| ReservoirOASIS | yes | **no** | yes | **no** |
| RitualOASIS | yes | yes | yes | **no** |
| RoninOASIS | yes | **no** | yes | yes |
| RootstockOASIS | yes | **no** | yes | yes |
| SEEDSOASIS | yes | yes | yes | yes |
| SOLANAOASIS | yes | yes | yes | yes |
| SOLIDOASIS | yes | yes | yes | yes |
| SQLLiteDBOASIS | yes | **no** | yes | yes |
| SQLServerDBOASIS | yes | **no** | yes | yes |
| SafeOASIS | yes | yes | yes | yes |
| ScrollOASIS | yes | yes | yes | yes |
| ScuttlebuttOASIS | yes | yes | yes | yes |
| ScyllaDBOASIS | yes | yes | yes | yes |
| SeiOASIS | yes | **no** | yes | yes |
| SelfProtocolOASIS | yes | **no** | yes | **no** |
| SignProtocolOASIS | yes | **no** | yes | **no** |
| SnowflakeOASIS | yes | yes | yes | yes |
| SolrOASIS | yes | yes | yes | yes |
| StargateOASIS | yes | **no** | yes | **no** |
| StarknetOASIS | yes | yes | yes | yes |
| StellarOASIS | yes | yes | yes | yes |
| StoryProtocolOASIS | yes | **no** | yes | yes |
| SubqueryOASIS | yes | yes | yes | **no** |
| SuiOASIS | yes | **no** | yes | yes |
| SuiZkLoginOASIS | yes | **no** | yes | yes |
| SupabaseOASIS | yes | yes | yes | yes |
| SurrealDBOASIS | yes | yes | yes | yes |
| SynapseOASIS | yes | **no** | yes | yes |
| TONOASIS | yes | yes | yes | yes |
| TRONOASIS | yes | yes | yes | yes |
| TablelandOASIS | yes | **no** | yes | yes |
| TelegramOASIS | yes | **no** | yes | yes |
| TelosOASIS | yes | yes | yes | yes |
| TemporalOASIS | yes | yes | yes | **no** |
| TenderlyOASIS | yes | **no** | yes | **no** |
| TheGraphOASIS | yes | **no** | yes | yes |
| TheSandboxOASIS | yes | **no** | yes | **no** |
| ThreeFoldOASIS | yes | **no** | yes | yes |
| TigrisOASIS | yes | yes | yes | **no** |
| TimescaleDBOASIS | yes | yes | yes | yes |
| TursoOASIS | yes | yes | yes | yes |
| TypesenseOASIS | yes | yes | yes | yes |
| UpstashOASIS | yes | yes | yes | yes |
| UrbitOASIS | yes | **no** | yes | yes |
| ValKeyOASIS | yes | yes | yes | yes |
| VercelKVOASIS | yes | yes | yes | **no** |
| WRLD3DOASIS | yes | **no** | yes | yes |
| WakuOASIS | yes | **no** | yes | yes |
| WeaviateOASIS | yes | yes | yes | yes |
| Web3CoreOASIS | yes | yes | yes | yes |
| WorldIDOASIS | yes | **no** | yes | yes |
| WormholeOASIS | yes | **no** | yes | **no** |
| XMTPOASIS | yes | **no** | yes | **no** |
| XRPLOASIS | yes | yes | yes | yes |
| XataOASIS | yes | yes | yes | yes |
| ZapperOASIS | yes | **no** | yes | **no** |
| ZcashOASIS | yes | yes | yes | yes |
| ZeroDevOASIS | yes | **no** | yes | **no** |
| ZillizOASIS | yes | yes | yes | yes |
| ZkSyncOASIS | yes | **no** | yes | yes |
| ZkSyncSSOOASIS | yes | **no** | yes | yes |
| deBridgeOASIS | yes | **no** | yes | **no** |
| zkPassOASIS | yes | **no** | yes | **no** |

## Track 9 WEB4 sandbox UI checklist

Screens done 0/6. Each item requires real-backend action coverage, all nine browser and viewport combinations, approved baselines and its approved gallery entry. Sandy (GPT)

- [ ] HyperDrive Live
- [ ] CQL Playground
- [ ] Failover and Replication
- [ ] Import Your Data
- [ ] COSMIC ORM
- [ ] Ask Your Data

[UI gallery index](WIP/Testing/UI_GALLERIES.md)

- 20 Dec 2026 (Warp (Claude)): HyperDrive denominator note. 14 providers are excluded as non-data-stores, each with a code and vendor-page citation (see Docs/WIP/HyperDrive-Providers/HYPERDRIVE_UNPROVEN_PROVIDERS_2026-12-20.md, section Exclusions). That removes 42 cells, so track 5 reads 408/447 cells (149 storage providers x 3 features) instead of 408/489. The remaining unproven providers stay counted.
