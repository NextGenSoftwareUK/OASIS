# testharness-build-fix session: status (2026-11-25, late)

Done (on Development, claims DONE): harness builds 603b3222; harness CI gate PR 524; Algorand, TON, Zcash native storage 26/26.

AztecOASIS native storage: claimed (claims ddf016af). Worktree C:\Source\OASIS2-aztec, branch work/aztec-native-storage,
local commits 5088d039, 374e76cc, de36b357 (NOT pushed: CI queue was 32 > 20). Unit tests 10/10 locally;
the conformance test project builds. Push when the queue is <= 20; aztec-native-storage.yml compiles OasisKv (Noir) in
aztecprotocol/aztec 5.3.0, runs a local network + Kubo and the 26-check suite. After the first run, commit the uploaded
OasisKv artifact to contracts/oasis_kv/artifact/OasisKv.json.

MidenOASIS native storage: claimed (claims cd610e48). Plan: @miden-sdk/miden-sdk 0.18.1 (has a Node entry) in a
long-lived worker like Aztec's, against a local miden-node. Not started beyond scoping.

Miden: keeping the claim (cd610e48); adopting miden-native-storage-design.md. Compose v0.18.3 includes compose/{bootstrap,
validator,node,ntx-builder,funding-service,tx-prover,note-transport,otel-collector,router,explorer,telemetry,monitor}.yml;
next: find the minimal subset for submit+sync, then the MASM set_map_item component and the Node worker.

Miden findings (from @miden-sdk/miden-sdk 0.18.1 AGENTS.md + skills/web-client-usage/SKILL.md, prefer these over memory):
- Fixture: checkout 0xMiden/miden-node v0.18.3, MIDEN_*_IMAGE=ghcr.io/0xmiden/<svc>:v0.18.3, `docker compose up -d sequencer`
  (pulls validators, bootstrap, ntx-builder, otel deps); RPC 127.0.0.1:57291. Fees: fund via compose funding-service
  (accounts.fundAccount(account, { faucetUrl })).
- Client: MidenClient.create({ rpcUrl, storeName, seed, autoSync }); one live client per store.
- Contract: client.compile.component({ code: masm, slots: [StorageSlot.map("oasis::kv", new StorageMap())] });
  accounts.create({ seed, auth: AuthSecretKey, components:[component], storage:"public" }). Exports need @account_procedure.
- Writes: compile.txScript({ code, libraries:[{component}] }); transactions.execute({ account, script, waitForConfirmation:true }).
- Reads: account.storage().getMapItem("oasis::kv", keyWord) / getMapEntries("oasis::kv").
- MASM slot ref: const KV_SLOT = word("oasis::kv"); push.KV_SLOT[0..2] exec.active_account::... (check set_map_item name).

Miden worktree C:\Source\OASIS2-miden, branch work/miden-native-storage: oasis_kv.masm committed (set_entry over map slot oasis::kv; key [id0,id1,id2,half], value = 4x32-bit limbs of a SHA-256 half). Next: SdkBridge worker (MidenClient.create, compile.component namespace oasis::kv, accounts.create public + Falcon AuthSecretKey, fundAccount, transactions.execute; reads via account.storage().getMapItem/getMapEntries), C# backend, workflow.

Miden worker committed (decision: fixture deploys+funds the account and passes its id; each provider worker imports it and inserts the Falcon key from keySeed; every write is read back from committed state before it is acknowledged). Next: C# MidenSdkBridge + MidenLedgerKeyValueBackend (id limbs from sha256(key), two halves), rewire MidenOASIS onto KeyValueStorageProviderBase, workflow (needs funding-service URL from compose/funding-service.yml).

Miden provider complete locally: 5fb79875 (on 698b78b6, d5e200b6). Unit tests 10/10, conformance project builds. Fixed: MidenOASIS never set ProviderType. Not pushed: CI queue 40 > 20. Both work/aztec-native-storage and work/miden-native-storage push when the queue is <= 20 (background watch running).

Tracker probes: claimed (claims 03b1d9c7), worktree C:\Source\OASIS2-trackers, branch work/tracker-capability-probes, commit e4b725fa. All five pass capability-v1 5/5 locally against live APIs. Fixed LayerZeroV2OASIS: no User-Agent -> CloudFront 403, provider could never activate. Not pushed (queue). After CI: merge, update PROVIDER_MATRIX rows (Axelar, Hyperlane, LayerZeroV2, deBridge, Chainflip -> capability-v1 5/5) on Development + master, claims DONE.

Dead endpoints (claims 1e6bebf5): Connext postgrest + EigenLayer api + Chainlink functions-gateway hosts do not resolve; Gelato relay cert expired, current API needs X-API-Key (logged ACTIONS-FOR-DAVID GELATO-RELAY-API-KEY). Everclear api.everclear.org answers Cloudflare 1016 (origin down) on every path. Decision: move Chainlink Functions and EigenLayer reads on-chain via public Ethereum RPC (no account); recheck Everclear, else on-chain too.

Chainlink Functions fixed (d0324b5b on work/tracker-capability-probes): reads subscriptions via eth_call on mainnet Functions Router 0x65Dc..4bd6 through ethereum-rpc.publicnode.com; requests/writes explicit errors. 6/6 tracker probes pass live locally. Next: EigenLayer on-chain (DelegationManager reads), Everclear recheck, Gelato waits on key.

STOPPED (usage limit) mid-EigenLayer: nothing edited yet. Plan: rewrite EigenLayerOASIS.cs main reads on-chain via DelegationManager 0x39053d51b77dc0d36036fc1fcc8cb819df8ef37a on ethereum-rpc.publicnode.com (isOperator(address), delegatedTo(address)); staker/operator lists and AVS lists -> explicit errors (need an indexer); add probe to CrossChainTrackers.CapabilityTests. Pending pushes: background watch b8503n1k8 pushes aztec/miden/tracker branches when queue < 35 (it dies with the session; if not pushed, push manually).

EigenLayer fixed (b044019d): DelegationManager isOperator/delegatedTo via eth_call; 7/7 tracker probes pass live. CI round 2: Aztec failed AztecAddress.fromString (5.3 has fromStringUnsafe) -> fixed b2855a1c; Miden fundAccount 404 (local funding-service API is POST /request-funds returning note hex) -> fixed ff0116b3. All three branches pushed; round-3 runs in progress. Connext: Everclear api still 530/1016 -> deferred, recheck later.

Ritual (claims e548a272): RitualOASIS targets an Infernet node REST API (localhost:4000; routes api/status, api/containers do not exist in Infernet, which serves /health, /info, /api/jobs). Ritual docs (docs.ritualfoundation.org) now say Ritual Chain replaces Infernet entirely with native precompiles. Decision: rebuild RitualOASIS read side on Ritual Chain RPC https://rpc.ritualfoundation.org (eth_chainId 0x310 answers), not patch Infernet routes. Bittensor: taostats API now token-gated (BOT_GATE_TOKEN), old api retired -> needs key or subtensor RPC. Galadriel: devnet.galadriel.com cert wrong host (dead).

Ritual fixed (94b8b8f3): Ritual Chain RPC reads (pinned genesis; accounts; tx by hash); 8/8 probes pass live. CI: tracker probes green (run 45743880377). Miden round 4: bootstrap ok (earlier bootstrap-validator exit was intermittent), funding ok, consume failed (no receive_asset) -> account now built with basic wallet component (commit after b17c898e, not yet pushed: queue 44). Aztec round 4 running.

MERGED (2026-11-26): Development 7e1088a0 = Aztec (26/26 run 45743829006) + tracker probes up to 584ccd0d (run 45743880377). master 6dbab208 = matrix rows (Aztec + 7 adapters), Aztec status line, Gelato action. Claims 78f78eac: Aztec DONE, 5 trackers DONE, dead-endpoints PARTIAL (Gelato key, Connext origin down). Aztec worktree removed. Still open: Miden (wallet-component fix 0b8abb5d awaiting push+CI), Ritual (94b8b8f3 on tracker branch, awaiting CI then merge), Bittensor/Galadriel findings.

Bittensor (claimed): taostats.io/api/v1 now BOT_GATE token-gated. Keyless subtensor HTTP JSON-RPC works at https://entrypoint-finney.opentensor.ai (genesis 0x2f0555cc76fc2840a25a6ea3b9637146806f1f44b090c175ffde2a7e5ab36c03; lite.chain.opentensor.ai agrees). Plan: activation = chain_getBlockHash(0) check; account = state_getStorage System.Account (SS58 decode, blake2_128concat) -> free/reserved; subnets = SubtensorModule storage (twox128) -> holons; needs small C# xxHash64 + BLAKE2b with test vectors.

Bittensor done locally (92dee47e hashers, d513377f provider): subtensor RPC, Finney genesis, System.Account via SubstrateHashing (pinned vectors; probe confirms derived key = chain key). 9/9 probes live. Not pushed (tracker branch CI run for 94b8b8f3 pending); Miden 0b8abb5d CI pending.

Galadriel: devnet.galadriel.com redirects (307) with a wrong-host cert, explorer.galadriel.com 404, Chainlist lists no RPC for chain 696969. Decision: no live network to target; record GaladrielOASIS as blocked by retired upstream (no endpoint invented). Recheck if Galadriel publishes a new network.

Blockscout probe done locally (03ab0c45): capability + handler seam added; 10/10 probes live. MapLibre: a map provider (MapProviderBase), not an IOASISProvider, so capability-v1 does not apply; needs a maps-specific probe (not done). ENS: default is The Graph hosted service (shut down 2024; endpoint still answers but returns name:null), so its reads are not trustworthy; real fix = ENS registry/resolver via eth_call, which needs keccak-256 (namehash) - not started. Tracker branch tip 03ab0c45 not pushed (run 45752973355 for d513377f still queued).

ENS fixed (a127a4bd): Universal Resolver + registry owner via eth_call; 11/11 probes live. Tracker branch pushed at a127a4bd (superseded run cancelled).

Decentraland probe done (latest commit on tracker branch); fixed deactivation disposing its HttpClients. Findings for later: Akash default host api.akash.network no longer resolves (needs a current public Akash REST endpoint); ReadyPlayerMe api.readyplayer.me no longer resolves (service retired?); Ankr multichain API now needs a key; The Sandbox api.sandbox.game/v1 root 404 (paths unverified).

PAUSED 2026-11-26 (session keeper: weekly usage 90%). State:
- Development 7e1088a0: Aztec merged; tracker probes up to 584ccd0d merged. master 6dbab208 docs.
- work/miden-native-storage 0289f57c pushed, CI run 45753725053 queued (fix: @transaction_script syntax). Previous run reached funding OK.
- work/tracker-capability-probes: remote a127a4bd (run 45758578766 queued: Ritual, Bittensor, Blockscout, ENS); local 9d038517 adds Decentraland (NOT pushed). 12/12 probes pass locally.
- On resume: check both runs; merge green ones to Development + docs to master (matrix rows for Ritual, Bittensor, Blockscout, ENS, Decentraland); mark claims (e548a272 Ritual, 3f1d083b Bittensor, af37a2f2 Blockscout/ENS, 3fca0e8d Decentraland) DONE; push 9d038517.
- Open: Connext (Everclear down), Gelato (key), Galadriel (retired), MapLibre (map provider, different probe), Akash/ReadyPlayerMe hosts gone, Ankr needs key.

CI result (while paused): Miden run 45753725053 SUCCESS at 0289f57c (26/26 both modes per workflow jq gate) -> ready to merge on resume. Tracker run 45758578766 FAILED at a127a4bd -> inspect on resume.

2026-11-29 (Sonnet resume): Miden + tracker fixes were integrated by gpt-hyperdrive (bfaf7957, bcd32b71); verified on Development+master. Batch 2 Safe/Push/PoH/Holonym: 4/4 pass, run 46313272806, Development b50b0bfe, master docs, claim DONE; worktree removed.

STOPPED (usage limit) 2026-11-29: batch 3 (claims 0b8f21c6) pushed on work/capability-batch3, worktree C:\Source\OASIS2-cap3. Local: Civic + Self pass, Reclaim fails at activate (probably this PC's offline certificate revocation check: curl hit CRYPT_E_REVOCATION_OFFLINE; unconfirmed). Check the CI run; if green merge to Development, matrix rows to Development+master, claim DONE, remove worktree and branch.

2026-11-30: batch 3 fix pushed (265b5659, Reclaim User-Agent), 3/3 probes local; CI watched. Next-provider scan: Goldsky needs a user projectId; zkPass verifies locally (no service read); SubQuery default project api.subquery.network/sq/subquery/subql-starter is gone (404) and its activation treats {data:null} as success (res["data"] != null) -> fix that activation check next.

2026-11-30: batch 3 DONE (Development 742915b2, master 33aa196a). Goldsky/SubQuery activation fix: commit 19489eed on origin/work/graphql-activation (built OK); merge to Development in next batch (>=30 min after 742915b2), then claim DONE and delete branch. Worktree removed.

2026-11-30: provider lifecycle sweep DONE (Development ae5d2795; 12 providers, all build). Remaining: claim row DONE + work-log line (queued in background).

2026-11-30: no unclaimed keyless provider work left in this session's stream; remaining need accounts/projects (logged PROVIDER-API-KEYS-2026-11-30 in ACTIONS-FOR-DAVID, queued). MapLibre needs a maps-specific probe; Connext waits on Everclear API.

2026-11-30: PROVIDER-API-KEYS-2026-11-30 added to ACTIONS-FOR-DAVID. Everclear still 530; MapLibre/map controls owned by gpt-hyperdrive (work/gpt-oportal-map-contro). This stream has no unclaimed keyless work left.

2026-11-30 (after reboot): gate flake fixed (run 46417407915: parallel restores raced on shared project.assets.json); restore now sequential in Scripts/CI/AllProviderTestHarnesses.proj, merged. work/hd-current in OASIS2-hyperdrive has uncommitted changes that are not this session's (6 provider UnitTests files + submodules): left untouched.

2026-11-30: nothing unclaimed left for this stream (rest need keys, Everclear, or other owners). Removed this session's scratch (146MB Miden packages, temp files). C: 20 GB free; other worktrees belong to other sessions.

2026-11-30 TestHarness RUN area (claim work/harness-run): gate was restore-only until 448233eb (real build 46446750970 ok). Baseline 26/172 pass (run 46446747887). Ledger Docs/WIP/HyperDrive-Providers/TESTHARNESS_RUN_LEDGER.md (Dev f258c75e, master 56390cc9). Next: service containers for needs-backend; EOSIO/Arbitrum/Ethereum/Solana null refs; pty for ReadKey harnesses; no-usable-constructor four. Branch work/harness-run holds the run workflow (not merged to Development).

2026-11-30: harness runs 41/172 (run 46458796202). work/harness-run merged (Development fe5d36be; master ledger 19258ae8). Next: errors-reported rows with local backends; Redis family encryption key env; MySQL/SQLServer conn strings; Solr core; Chroma API; EOSIO still needs-backend (other ops may still lack not-activated guards).

2026-11-30: harness runs 42/172 (run 46467332750). SQLite default dir + error cause fixed; Timescale isolated; refusals classified needs-config (48), needs-backend 46, errors 22, crash 13. SQLite harness itself sends local-time DeletedDate (harness fault, not changed). Next: errors-reported leftovers (Postgres/SQLServer conn strings, Chroma API version, Solr core, RavenDB/SurrealDB config, NEAR broken pipe), 4 'no usable constructor' crashes.

HAND-OVER (2026-11-30, session context 96% full; continue in a FRESH session)
Task: run every provider TestHarness; fix failures in provider code, not harness. Claim row "Run every provider
TestHarness..." (work/harness-run) is IN PROGRESS on the claims branch.
State: 42/172 pass (run 46467332750). Development 6f122041; ledger Docs/WIP/HyperDrive-Providers/TESTHARNESS_RUN_LEDGER.md
(Development + master 84961e5a). CI: .github/workflows/provider-testharness-run.yml (push to work/harness-run or dispatch),
Scripts/CI/run_testharnesses.py; artifact harness-results (results.csv + logs). Run takes ~20 min.
Next: errors-reported: PostgreSQL/CockroachDB/PlanetScale/SQLServer connection-string settings; Chroma 400 (API
version vs image); Solr 404 (core name); RavenDB null arg and SurrealDB URI (settings); NEAR broken pipe; Mongo 'testkey'
FormatException. crash: AzureStorage/GUN/OrbitDB/Matrix "no usable constructor". Then more backends (Redis family needs
encryption-key setting; chain devnets). EOSIO/Ethereum/Arbitrum/Solana: only the exercised operations have the
not-activated guard; other operations may still throw NullReferenceException.
Tooling notes: use `git -c gc.auto=0 -c maintenance.auto=false` (auto maintenance hangs fetches); the pre-push hook
takes ~47 s; ledger updates push to Development (merge) and master. Not-mine uncommitted changes exist in
C:\Source\OASIS2-hyperdrive (6 UnitTests files + submodules) - leave them.

2026-11-30 late: harness runs 50/172 (run 46532149098). work/harness-run merged (Development 216bd2de); ledger Development 438d7065, master 93ca17cb. Next: Couchbase WaitUntilReady (provider), NEAR bridge npm packages in CI, harness factories cannot pass byte[]/string[]. Claim stays IN PROGRESS.

2026-12-01: harness runs 53/172 on work/harness-run (NOT yet on Development; run 46538153447; Couchbase still times out: its harness server setup). Dependency alerts DONE: Development 17e1189b, master 63f5ba45 docs, ledger DEPENDENCY_VULNERABILITY_LEDGER.md, 570/592.
2026-12-01: harness 53/172 merged to Development with ledger. Open: Couchbase "0 nodes" in CI (undiagnosed).
2026-12-01: harness 55/172 on Development; Couchbase fixed (127.0.0.1).
2026-12-01: harness 61/172 on Development. MinIO image switched to ghcr.io/coollabsio mirror, NOT yet verified by a run.
2026-12-01: headline 36/172 FULL PASS (save+load verified), 41 activate; run 46578129648; Development 3b460c15, master e80052d8. Earlier 61/52/39 figures included weaker evidence. Next: no-round-trip and no-proof rows.
2026-12-01: 40/172 full pass, 43 activate (run 46582120752). Remaining rows need devnets/servers/keys or are not storage providers (see ledger).
2026-12-01: 56/145 applicable full pass (57 activate), run 46596050781. Anvil + solana-test-validator in CI. Next: other chains with existing native fixtures.
2026-12-01: 59/145 full pass (run 46609667481): Anvil, Solana validator, Stellar quickstart, standalone XRPL in CI. Next: Aptos (port 8080 clash with Weaviate), Zcash, Sui, Algorand.
2026-12-01: 60/145 full pass (run 46615333019), Zcash regtest added. Next: Aptos, Sui (port clashes: weaviate 8080, minio 9000), Algorand.
2026-12-01: 61/145 full pass (run 46625059693), Aptos added. Next: Sui (node port configurable; needs deploy script), Algorand (app deploy).
2026-12-01: 62/145 full pass (run 46630226211), Sui added; Pinot port fix. Next: Algorand (app deploy), then remaining need keys/servers.
2026-12-01: 63/145 full pass (run 46639839872), Algorand LocalNet added.
2026-12-01: 64/145 full pass (run 46661087363), TON added.
2026-12-01: 67/145 full pass (run 46666331415); Cosmos/Cardano/Starknet in parallel jobs (provider-testharness-run.yml jobs chains + results).
2026-12-01: 71/145 full pass (run 46684780730).
2026-12-01: 72/145 full pass (run 46698788471).
2026-12-01: 73/145 full pass (run 46713626970), Bitcoin added. Not done: Polkadot (bootstrap outputs), Miden, Aztec, NEAR, TRON.

HAND-OVER 2 (2026-12-01, session context 82% full; continue in a FRESH session)
State: 73/145 applicable full pass, 74 activate (run 46713626970). Development 3693b4cb, ledger master 75c6c731.
Headline = full pass (verified save+load) / applicable. Ledger: Docs/WIP/HyperDrive-Providers/TESTHARNESS_RUN_LEDGER.md.
How to add a chain: Scripts/CI/chains/<chain>.sh writes a settings file; add {chain, harness} to jobs.chains.matrix in
.github/workflows/provider-testharness-run.yml; harness gets an env guard that calls LocalChainRoundTrip.RoundTripAsync
(Providers/Blockchain/TestProjects/Shared). Push to work/harness-run triggers the run (~30 min); merge the verified commit
into Development, then update the ledger counts and table on Development and master from artifact harness-results/results.csv.
Push to Development at most every 30 minutes. Chain job logs are readable only after the whole run finishes.
Next, in order:
- Polkadot: .github/workflows/polkadot-native-storage.yml (Binaryen 120+124, Rust 1.88, substrate-contracts-node v0.42.0,
  bootstrap-local-native.mjs + bootstrap-local-record-owner.mjs). Still to find: the env names read by
  PolkadotStorageConfiguration.FromEnvironment and where the bootstrap writes contract/code hash/owner.
- Miden (miden-native-storage.yml: compose stack + deploy via the bridge worker), Aztec (aztec-native-storage.yml: local
  network + compiled OasisKv). Both heavy; give each its own job.
- NEAR and TRON deploy inside C# tests; the harness needs its own deploy step.
- Accounts: HARNESS-PROVIDER-ACCOUNTS-2026-12-01 in ACTIONS-FOR-DAVID. Cloud harnesses also need a job with egress to
  that one service once secrets exist.
Tooling: shell tool turns "\\" into "\" inside heredocs: write Python helpers with the Write tool. Git plumbing with a
private GIT_INDEX_FILE per script (never share one between concurrent scripts). Always git -c gc.auto=0 -c maintenance.auto=false.
Uncommitted changes in C:\Source\OASIS2-hyperdrive (6 UnitTests files + submodules) are not this session's: leave them.
2026-12-01: 75/145 full pass (run 46731466261), Polkadot added. Aztec job pushed (82549780), result pending.
2026-12-01: 76/145 full pass (run 46741415180): Aztec added, per-chain harness limit 480 s. Local chains done except NEAR and TRON (need a deploy step in the harness).
2026-12-01: 79/145 full pass (run 46751640758). Open: TRON (TRE timestamps invalid on deploy; getnowblock has no header), NEAR deploy step, accounts list in ACTIONS-FOR-DAVID.
2026-12-01: 81/145 full pass (run 46774779791): TRON, NEAR, Cardano, Miden all pass. All local chain fixtures now run.
2026-12-02: 85/145 full pass (run 46787748411): SOLID, Celestia, Redshift, GUN added with local fixtures.
2026-12-02: 89/145 full pass (run 46801470120): OrbitDB, Marqo, Pinot, Appwrite added. Pinot provider fix: segment-unavailable counts as not yet served.
2026-12-02: 93/145 full pass (run 46816134307): EOSIO, Telos, SEEDS, Eclipse added.
2026-12-02: 96/145 full pass (run 46832597815): Pinecone, Zilliz, Upstash added. Upstash provider fix: plain application/json.
2026-12-02: paused at weekly limit with 119/145 landed; resume point recorded in TESTHARNESS_RUN_LEDGER.md (run 46962824323 in flight on c6a2f246).
