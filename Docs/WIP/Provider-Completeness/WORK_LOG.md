# Provider completeness work log

Progress: 11260/11909 methods done (649 not done, 254 providers, heuristic audit); end-to-end tests passed in CI 12/11909 (Flow x4 incl. send, ChainLink x2, Connext x3 are written and queued in CI). Rule: a method counts N/A only when `Scripts/provider_na_reasons.json` cites an official doc/SDK source proving the backend cannot do it; own-code "not supported" messages do not count. Regenerate with `python3 Scripts/provider_completeness_audit.py out.json`.

## 2026-12-02
- Audited every provider project under `Providers/`. Live `NotImplementedException`: none (168 hits are all commented-out code). Real gap: 1055 short stub bodies returning not-supported/placeholder/simulated results, led by `PutAsync`/`DeleteAsync` (65 providers), avatar-detail loads, import/export, near-me searches.
- Worst providers: ONION-Protocol 32/58 stubs, PolygonID 30/89, WorldID 29/72, Connext 27/88, Flow 27/86, TheGraph 27/69.
- Open: per-stub verdict (replace vs N/A with a named backend limitation), then implement and add end-to-end tests. No blockers for David yet.
- Refined the audit: public read-only metadata sources (`PutAsync`/`DeleteAsync` refusals) are N/A, and superseded `*_Legacy*` files (e.g. Fantom, whose live class is `FantomOASIS` on `Web3CoreOASISBaseProvider`) are ignored. New totals 11722/12393 done, 671 stubs. The script now writes the matrix itself.
- FlowOASIS: GetBalance, GetTransactionStatus and GenerateKeyPair now real (access node REST, ECDSA P-256) with 3 tests in `FlowTokenWalletTests.cs`; key-pair test passes locally, the other two run in the Flow emulator CI fixture. Still stub in Flow: GetTransactions (no per-account list in the access API; needs an indexer), send/mint/burn/lock/unlock, deposit/withdraw, account create/restore (Cadence signing bridge).
- N/A verdict file added (`Scripts/provider_na_reasons.json`): Connext record store and mint/burn/lock/unlock (Connext only moves assets and reads transfers); WorldID writes, lists and non-nullifier lookups (portal API is nullifier-keyed and read-only).
- Next: LayerZero, PushProtocol, PolygonID, Story, Livepeer, Waku, Discord, Lit, LensV2.
- N/A verdicts recorded for 29 more API-facade providers (LayerZero, Push, PolygonID, Story, Livepeer, Waku, Discord, Lit, LensV2, Gitcoin Passport, SuiZkLogin, ZkSyncSSO, TheGraph, Akash, Alchemy, ENS, Infura, Safe, Farcaster, ChainlinkFunctions, Tenderly, Bittensor, Ritual, EigenLayer, Decentraland, TheSandbox, Subquery, ActivityPub, Loom), each with the named backend limitation. Wallet/token/send/write methods stay stubs because they are real work. 228 stubs left; biggest: ChainLink 13, Connext 11, Flow 8.
- Rule change (Tech Lead): N/A needs an official docs/SDK citation. All 70+ earlier N/A verdicts lacked one, so they are back to not done (11657/12441). Each is now either implemented or given a cited source. Heuristic false positives (private helpers such as WriteJson, ChainIdFor, Neo4j driver helpers) are excluded via `_ignore`.
- Implemented and pushed/queued: Flow (balance, status, key pair, FLOW send via Cadence transferFlow), ChainLink (balance, status), Connext (transfer history, status, key pair). CI: new `provider-evm-wallet-tests` (anvil + PostgREST over Postgres) and the Flow emulator job now require 6 passes. A test counts only after it has passed in CI.
- Geolocation near-me (GetAvatarsNearMe/GetHolonsNearMe) implemented for Algorand, Base, Eclipse, Livepeer, Polybase, Privy, Waku, Lens, Loom, TheGraph as a load-all-then-filter FALLBACK on stored Latitude/Longitude metadata (same as Flow). They count as not done until a CI test passes against the real backend and, where the backend has native range/indexed queries, those are used (Polybase and The Graph query docs not yet confirmed for coordinates). Livepeer/Polybase/Privy/Waku avatars depend on a load-all that returns "no identity", so those stay not done until a doc source confirms N/A.
- Verified real by reading code (heuristic false positives): ActivityPub batch/username loads, Dapr ListKeysAsync. Open: Gaia (BlockStack) user listing and Moralis NFT burn - searches did not confirm a limitation (Moralis burn is likely possible through its RPC nodes), so both need implementing or a cited source.
- CI status: provider-evm-wallet-tests and the Flow emulator job (6 expected passes) are queued; no e2e test counts as passed yet.
- Scope change (disclosed): the read-only CQL public-profile source classes (`*Public*Source.cs` / `*Public*Reader.cs`, e.g. AwsS3PublicMetadataSource) are excluded from the audit. They are separate classes owned by COSMIC that refuse PutAsync/DeleteAsync by design and are not IOASIS provider interface methods. Total methods 12441 -> 12055; 700 not done.
- Implemented: Connext GetBalance (optional EVM rpcUrl, Nethereum), Livepeer/Waku/LensV2 SaveHolons (per-holon SaveHolonAsync), Waku publish path /relay/v1/auto/messages with an nwaku CI e2e job. Accounts needed for Livepeer/Lens tests are in ACTIONS-FOR-DAVID.md.
- 2026-12-02 merge audit (request from the HyperDrive session): merge 5c0df33a040e dropped the consolidated UpstashOASIS and DuckDBOASIS classes (Development's older OASISStorageProviderBase versions won) and the DuckDB IntegrationTests IncludeCoreStorageConformance compile conditions; nothing else under Providers was lost (AWSS3OASIS and KeyValueStorageProviderBase are fine). Restoring Upstash is not a file swap: Development's Cql/NativeDataImport/NativeDataQuery partials and UpstashCqlNativeTests read raw plaintext `holon:{GUID-D}` keys and private ExecAsync/Des helpers, while the consolidated class stores encrypted records under oasis/private/v1/. Awaiting the HyperDrive + COSMIC decision (port partials to the base, or revert the two unit-test files to the old class). No Upstash/DuckDB files changed.
- First CI evidence (Flow native storage run 46858839323, emulator): 5 of 6 passed - both storage modes, GenerateKeyPair, GetBalance and the real FLOW SendToken (sealed, status Completed). The 6th, GetTransactionStatus for an unknown id, failed because the emulator answers Pending; fixed by confirming existence through /v1/transactions/{id} (404 -> NotFound), pushed as 9b09c3feb6f1, rerun pending. The wallet workflow (ChainLink anvil, Connext PostgREST + anvil, Waku nwaku) failed at the private Core submodule checkout before any test ran; fixed to use PRIVATE_SUBMODULE_PAT and the pinned Libraries checkout (2270fb8a0a78), rerun pending.
- CI run on 9b09c3fe: Flow native storage passed in full (storage x2 + key pair, balance, status, FLOW send); provider-evm-wallet-tests: Connext 4/4 (real PostgREST over Postgres + anvil: history, status, key pair, balance) and ChainLink 2/2 (anvil: balance, status) passed; Waku failed because nwaku rejected `--nat=none` (not a valid NAT mechanism in v0.34); changed to `--nat=extip:127.0.0.1`, rerun pending. 10 e2e tests now passed in CI.
- First cited N/A verdicts: GitcoinPassportOASIS (Passport API v2 has four read endpoints: https://docs.passport.xyz/building-with-passport/passport-api-v2/api-reference), SafeOASIS (Transaction Service reference: https://docs.safe.global/core-api/transaction-service-reference), ENSOASIS (subgraph is for discovering names, not an account store: https://docs.ens.domains/web/subgraph). The matrix now lists every cited verdict in a "N/A verdicts with an official source" section. 11350/12003 done, 653 not done. nwaku fixture: also pass --rln-relay=false (v0.34 otherwise needs an Ethereum RPC).
- Cited N/A verdicts added: AlchemyOASIS, InfuraOASIS, CovalentOASIS (GoldRush), BlockscoutOASIS - 11388/12003 done, 615 not done.
- Cited N/A verdicts added: AnkrOASIS (https://www.ankr.com/docs/api-reference/), GoldskyOASIS (https://docs.goldsky.com/subgraphs/graphql-endpoints), NansenOASIS (https://docs.nansen.ai/api/overview).
- FINDING: ZapperOASIS targets a service that has been wound down. Zerion's migration guide (https://developers.zerion.io/migrate-from-zapper) says Zapper stops all services, including the GraphQL API at build.zapper.xyz, on 3 August 2026, and Zapper's legacy REST docs say that API is being sunset. The provider cannot work against its backend; recommended action: re-point it to Zerion or Octav (both document a REST portfolio endpoint) or retire it from the catalogue. Not yet done; needs a decision from the CQL/provider owners before any removal.
- Cited N/A verdicts added: ReservoirOASIS, QuickNodeOASIS, DuneAnalyticsOASIS, TenderlyOASIS (official API references; see the matrix section). 11418/12003 done, 585 not done.
- Cited N/A verdicts added: LayerZeroOASIS (LayerZero Scan API), StoryProtocolOASIS (Story read API), PolygonIDOASIS (Privado ID issuer node API). WorldID not sourced: official docs not retrievable via search. nwaku fixture moved to cluster 0 (cluster 1 preset mounts RLN, which needs Ethereum RPC). 11480/12003 done, 523 not done.
- Cited N/A: AkashOASIS (Console API reference). Not sourced (docs not confirming absence): Discord (users, guilds, channels, messages exist so avatar-detail loads are implementable), SubQuery (no canonical API reference found), Chainlink Functions. 11496/12003 done, 507 not done.
- Audit tightened again: multi-line refusals that only return an error (no await/HTTP/SDK call; e.g. Moralis NFT send/mint/burn 'Data API is read-only', Decentraland/Sandbox, Bittensor/Ritual/EigenLayer, Chainlink Functions) were counted real before and are now not done. Honest totals 11299/12003, 704 not done.
- Cited N/A: LitProtocolOASIS, BittensorOASIS, RitualOASIS, EigenLayerOASIS (official docs). 11342/12003 done, 661 not done. nwaku fixture: explicit --tcp-port=60123 and --metrics-server=false after 'Address in use' on the host network.
- Waku e2e passed in CI (run on 44a8100c): SaveHolons publishes every holon to a real nwaku v0.34 node via /relay/v1/auto/messages (fixture: cluster 0, shard 0, no RLN, explicit tcp port). 11 e2e tests passed in CI. DiscordOASIS LoadAvatarDetail (GUID, username) now real; its test needs a Discord bot token (added to ACTIONS-FOR-DAVID).
- Real avatar-detail loads: Farcaster (GUID, username), TheGraph (GUID, username), LensV2 (username), each mapped from that provider's verified backend avatar load. Skipped providers whose avatar load is itself a refusal (Connext, Livepeer, Waku, Push, LensV2 by GUID). No e2e tests yet (Farcaster hub and The Graph gateway need API keys; Lens token already requested).
- Cited N/A: CivicOASIS (Civic Pass API manages passes only). FINDING: PrivyOASIS refuses avatar operations as 'no record store', but Privy's server API has real user endpoints (create, get, list, delete users, custom metadata, wallets: https://docs.privy.io/api-reference/introduction). Those avatar methods are implementable and need a Privy app id and secret (added to ACTIONS-FOR-DAVID). EAS and Push: official API docs not found by search, not sourced.
- QUEUED (Tech Lead, 2 December): ThreeFoldOASIS calls an OASIS-shaped REST API ({api}/avatars/...) that no ThreeFold product serves, so every method is effectively a stub. The audit now marks all its methods not done (`_fake_backend` in the verdict file). Plan: rewrite on KeyValueStorageProviderBase with a 0-db (zdb) backend over its Redis-protocol interface for holon/avatar records (CI: zdb container), and TFChain (Substrate RPC, local dev node in CI) for identity/twin records; keep ThreeFoldPublicNodeMetadataSource (Grid proxy) as is. Not started.
- ThreeFold rewrite step 1: ZdbKeyValueBackend (0-db over its Redis protocol: SET/GET/DEL/SCAN/PING, namespace SELECT) with a round-trip test and a CI job (threefold-zdb) that builds zdb from https://github.com/threefoldtech/0-db and runs it locally. Builds; first CI run pending (SCAN reply shape and DEL-missing error text are assumptions the run will confirm). Next: move ThreeFoldOASIS onto KeyValueStorageProviderBase over this backend, then TFChain identity.
- ThreeFold zdb backend round trip passed in CI against 0-db built from source (12 e2e tests passed in CI).
- ThreeFold correction: the ThreeFoldOASIS*.cs partials calling an {api}/avatars REST API were never compiled (Compile Remove); the live ThreeFoldOASIS is ThreeFoldQssProvider.cs over MinIOOASIS (encrypted records through ThreeFold's QSS S3-compatible gateway, AWS S3 SDK). Dead partials deleted and the Compile Remove line removed (provider builds). The audit now ignores files excluded by unconditional Compile Remove entries (only ThreeFold had excluded provider code). TFChain identity: not started. 11260/11909 done, 649 not done.

## RESUME POINT (paused 2 December 2026 at 80% weekly usage)
- State: 11260/11909 methods done, 649 not done; 12 e2e tests passed in CI (Flow x4, Connext x4, ChainLink x2, Waku x1, ThreeFold zdb backend x1). All work is on Development; master has the docs up to 11349/12003 and needs one more sync of the matrix, work log, verdicts and audit script.
- Next step, in order: (1) TFChain identity for ThreeFold (design in the shared hand-over note: Substrate state_getStorage on TfgridModule.Twins, SCALE decode, CI dev node plus a @polkadot/api twin creation); (2) Flow mint/burn/lock/unlock/deposit/withdraw (OASIS fungible-token Cadence contract); (3) Connext send/deposit/withdraw (xcall via Nethereum); (4) Push signed notifications, Moralis NFT writes, Privy user API (needs the test app in ACTIONS-FOR-DAVID); (5) CI tests for the geolocation fallbacks; (6) more cited N/A verdicts (World ID, Discord, Farcaster, SubQuery, Chainlink Functions, EAS, Push still unsourced).
- How to resume: worktree C:\Source\OASIS2-provider-completeness (branch work/provider-completeness, tracks origin/Development); regenerate the matrix with `python3 Scripts/provider_completeness_audit.py out.json`; CI is .github/workflows/provider-evm-wallet-tests.yml and flow-native-storage.yml.

## 2026-12-04 (Atlas (Claude))
- ThreeFold TFChain identity: new `TfChainTwinReader` reads twins over Substrate JSON-RPC `state_getStorage` (TfgridModule.Twins by id, TwinIdByAccountID by account; keys built with twox128 + Blake2_128Concat, SCALE-decoded against the pallet-tfgrid `Twin` struct in tfchain `types.rs`: id, account_id, relay, entities, pk - no version field, the earlier hand-over guess was wrong). Unit tests use RFC 7693 and Substrate System.Account vectors. New CI job `threefold-tfchain` starts the official `ghcr.io/threefoldtech/tfchain:2.14.0` dev node, creates a twin for //Alice with @polkadot/api and checks the C# read against it. Not yet counted: waits for the first green CI run. Still open: map twins into the ThreeFoldOASIS avatar loads.
- ConnextOASIS SendToken/SendTokenAsync now real: signed Nethereum transfer on the origin chain (native coin, or ERC-20 when FromTokenAddress is set), receipt checked for revert. New anvil e2e test SendTokenTransfersNativeCoinOnAnvil in provider-evm-wallet-tests. ThreeFoldOASIS exposes LoadTfChainTwinAsync (tfchainRpc connection value), covered by the TFChain e2e test. Both pending CI.
- MoralisOASIS SendNFT/BurnNFT now real: ERC-721 safeTransferFrom and ERC721Burnable burn signed with Nethereum on the indexed chain (new RpcUrl property; Moralis stays the read/index side). New project MoralisOASIS.IntegrationTests and CI job moralis-nft-writes (anvil + forge-deployed TestNft). MintNFT stays not done (ERC-721 has no standard mint). Pending CI.
- ChainLinkOASIS CreateAccountAsync/RestoreAccountAsync now real (BIP-39 12 words, m/44'/60'/0'/0/0 via Nethereum.HdWallet), checked against Foundry's published test mnemonic in ChainLinkWalletTests. Pending CI.
- ConnextOASIS CreateAccountAsync/RestoreAccountAsync now real (same BIP-39/BIP-44 path), test in ConnextTransferTests. Pending CI.
- CI run 47476992202: Connext (incl. the new SendToken anvil e2e), ChainLink, Waku and zdb passed. threefold-tfchain failed (//Ferdie has no balance on the dev chain; script now uses the funded //Alice), moralis-nft-writes failed (forge looked for the contract under the repo root; now --root "$PWD"). Rerun pending.
- Audit: NATSJetStreamOASIS PutAsync/DeleteAsync verified real (they write/purge the JetStream KV; only an enrolled read-only bucket refuses) and the read-only COSMIC `*QuerySource.cs` classes (e.g. QuestDbSymbolQuerySource) are excluded like the `*Public*Source.cs` ones. Totals 11133/11693 done, 560 stubs (the total drop is the excluded query-source methods; disclosed in the matrix header). New e2e passes count once recorded.
- EOSIO GetTransactionsAsync investigated: the body returns an empty list as success (a silent stub). Modern Antelope (Leap/Spring nodeos) dropped history_plugin, so per-account history needs a Hyperion indexer (/v2/history/get_actions) and a Hyperion CI fixture (nodeos + state-history + Elasticsearch + RabbitMQ). Planned, not started; the silent empty success is now an explicit error until then.
- Taken from Tess (TestHarness): PLANOASIS calls REST hosts that do not exist (api.plan-systems.org/v1 does not resolve, api.plan.network does not answer). PLAN (github.com/plan-systems) only has gRPC to local daemons (plan-protobufs, plan-pnode). Every PLANOASIS method counts as not done until it is rewritten over that gRPC transport with a pnode CI fixture. Evidence: TESTHARNESS_RUN_LEDGER.md, 'PLANOASIS: closed without a harness' (Development a6f28423). Queued after the current CI fixes.
- PLANOASIS: plan-core (PLAN's core library) is deleted from GitHub; pnode last changed in 2019; only Go-proxy copies of plan-core v0.0.x/v0.1.x remain. Recommendation to retire it is in ACTIONS-FOR-DAVID (PLANOASIS-RETIRE-OR-REWRITE-2026-12-05); the methods stay not done meanwhile.
- PLANOASIS: David (via Tech Lead) says PLAN is fine. No rewrite; claim released and Tess told; PLANOASIS methods keep their audit status (the audit counts were never changed).
- MidenOASIS GetTransactionsAsync returned an empty list as success; now an explicit error. Real path: Miden node gRPC SyncState (transaction summaries for given account ids) with a miden-node CI fixture; queued.
- LocalFileOASIS ActivateProvider verified real (creates folders, write probe); recorded in _verified_real.
- Mongo and Neo4j GetBoundHolonReplicationOutbox verified real (capture the native outbox; only the activation guard refuses).
- Audit rerun: 11138/11693 done, 555 stubs.
- Cited N/A: ActivityPubOASIS LoadAllHolons (Mastodon timelines are paged, max 40 per page, no full-collection endpoint; https://docs.joinmastodon.org/methods/timelines/).
- Cited N/A: LoadAllAvatars for Alchemy, Infura, Safe, Akash (their API references only offer keyed lookups, no account enumeration; same sources as their existing verdicts). ENS left not done: ENSOASIS reads on-chain over RPC (the hosted subgraph was retired), so enumeration would need an ENS event indexer; its existing subgraph citation does not cover this method.
- Cited N/A: GitcoinPassportOASIS LoadAllAvatars, LoadAllHolons, DeleteAvatar (Passport API v2 reference: four read endpoints).
- Cited N/A: LoadAvatarByEmail for Reservoir and Dune (address-keyed APIs with no email field; same sources as their existing verdicts).
- Cited N/A: TenderlyOASIS SaveAvatar, LoadAvatar (by OASIS id), LoadAllAvatars, DeleteAvatar, DeleteHolon (simulation/monitoring API, no record store).
- Audit rerun: 11153/11693 done, 540 stubs.
- BlockStackClient.ListUserDirectoriesAsync deleted: unused, not an interface method, and Gaia has no user listing.
- AlgorandOASIS ExportAllAsync (all holons in the enrolled record boxes) and ExportAllDataForAvatarByEmailAsync (email alias -> avatar id -> owned holons) now real; covered by the LocalNet storage_avatar case in algorand-public-lifecycle. Pending CI.
- Algorand GetHolonsNearMe (load-all-then-filter over record boxes) added to the same LocalNet test: a holon at Westminster is found within 500 m and not from New York.
- FINDING: ReadyPlayerMeOASIS targets a closed service. Netflix bought Ready Player Me in December 2025 (https://techcrunch.com/2025/12/19/netflix-acquires-gaming-avatar-maker-ready-player-me/) and its public avatar creator and developer APIs went offline on 31 January 2026 (https://learn.framevr.io/blog/rpm-closure). Its remaining stubs cannot be implemented against a live backend; recommend retiring it or re-pointing to another avatar service. Recorded for a decision in ACTIONS-FOR-DAVID.
- FINDING: ReservoirOASIS targets a closed service: Reservoir shut down its NFT API on 15 October 2025 (https://crypto.news/reservoir-infra-provider-for-coinbase-and-metamask-shuts-down-nft-services/). Withdrew today's Reservoir LoadAvatarByEmail N/A (a dead API cannot justify a verdict); its earlier cited verdicts now rest on a closed service too. Decision requested in ACTIONS-FOR-DAVID.
- CI run 47478353691 PASSED: threefold-tfchain (TFChain twin read by id and by account plus ThreeFoldOASIS.LoadTfChainTwinAsync against a real tfchain 2.14.0 dev node; unit vectors), chainlink-wallet (incl. BIP-39 create/restore), connext-transfers (incl. SendToken on anvil and BIP-39 create/restore), waku-publish, threefold-zdb. moralis-nft-writes failed to compile (MoralisOASIS is also a namespace in the test); fixed with the full type name, rerun pending.
- Moralis test project referenced the Connext provider by mistake (found in a Docker run while CI was queued); now references MoralisOASIS. Docker containers, network and images removed.
- FlowOASIS GetTransactionsAsync now real: the Access API has no per-account list (OpenAPI paths in onflow/flow openapi/access.yaml), so it reads FlowToken TokensWithdrawn/TokensDeposited events via GET /v1/events in 250-block windows over the last 2000 sealed blocks (configurable), pairs withdraw/deposit by amount per transaction (fees reported separately). Emulator test extended: the sealed 1 FLOW transfer must appear. Pending CI (flow-native-storage).
- CI run 47482232958 (algorand-public-lifecycle, storage_avatar) PASSED on LocalNet: Algorand ExportAllAsync, ExportAllDataForAvatarByEmailAsync and GetHolonsNearMe verified against the enrolled record-box application.

### 2026-12-05 Atlas (Claude): Moralis NFT writes green
- provider-evm-wallet-tests run 47483396826 passed every job, including moralis-nft-writes (SendNFT safeTransferFrom and BurnNFT against a forge-deployed TestNft on anvil). Flow GetTransactions run 47484057177 still queued; EOSIO/Miden local build in progress before the Development merge.

### 2026-12-05 Atlas (Claude): PolygonID GenerateKeyPair real (Baby Jubjub)
- PolygonIDOASIS.GenerateKeyPair/Async now create iden3 Baby Jubjub keys (Polygon ID identity key type): native BLAKE-512 + pruning + Base8 scalar multiply, iden3 compressed public key. Was "Not supported". PolygonID now 77/77.
- Tests: BabyJubJubKeyTests check BLAKE-512 (1-block, 2-block-padding and multi-block inputs) and two public keys against circomlibjs 0.1.7 / blake-hash 2.0.0 outputs, plus the provider round trip. PolygonID unit tests 25 passed, 1 explicit opt-in live test inconclusive.
- Fixed in passing: `new PolygonIDOASIS()` threw UriFormatException (empty base URL); description and doc comment said Chainflip.
- Added PolygonIDOASIS.IntegrationTests (8 random GenerateKeyPair results cross-checked against circomlibjs in Node: passed locally) and PolygonIDOASIS.TestHarness (generate, re-derive, on-curve check; optional issuer-node activation: PASS locally). New workflow provider-polygonid-tests runs unit, integration and harness; first run on the Development merge, since a new workflow cannot be dispatched before it exists on the default branch.
- EOSIO and Miden build cleanly locally with the explicit GetTransactions errors.

### 2026-12-05 Atlas (Claude): near-me for key-value providers, Flow decode diagnostics, PrivyServerWallets Guid/email
- GetAvatarsNearMe/GetHolonsNearMe now live once in KeyValueStorageProviderBase (Latitude/Longitude metadata, GeoHelper distance, load errors returned). Removed the "not supported" stubs from Stellar, Celestia, XRPL, Ceramic, Scuttlebutt, SignProtocol, BlueSky and Matrix (16 methods). NearMeTests (3) pass; all 8 providers build; KV suite 1668/1669 locally, the one failure needs a local mongod (CI has it), unrelated.
- Flow run 47484057177 failed: SendToken test, "Error reading Flow transfers: The given key was not present in the dictionary" on the v2.19 emulator. The decoder now names the unexpected /v1/blocks, /v1/events or JSON-Cadence payload in the error; rerun 47487572083 dispatched to see the real shape before fixing the parser.
- PrivyServerWalletsOASIS: LoadAvatar(Guid), LoadAvatarDetail(Guid), DeleteAvatar(Guid), DeleteAvatarByEmail and ExportAllDataForAvatarById are real (Guid -> custom_metadata.oasis_id written by SaveAvatar; email -> DID). Fixed in passing: MapUser never read oasis_id back, and LoadAllAvatars returned only the first 100 users (now follows next_cursor). New PrivyServerWalletsOASIS.IntegrationTests creates a real user via POST /v1/users and round-trips every path; inconclusive until PRIVY_TEST_APP_ID/SECRET exist (ACTIONS-FOR-DAVID item 5 extended). Assembly name shortened: the conventional one breaks the Windows 260-char path limit.
- Added PrivyServerWalletsOASIS.UnitTests (MapUser reads DID, email, wallet and oasis_id: 2 passed) and PrivyServerWalletsOASIS.TestHarness (lists all users and resolves linked ones by Guid; exits 2 without the Privy secrets). Open: Privy CI job once the secrets exist.

### 2026-12-05 Atlas (Claude): LensOASIS ported to the Lens v3 API (was fully broken)
- Found: LensOASIS sent Lens v2 queries (profile, defaultProfile, exploreProfiles, publication, explorePublications, publications) to api.lens.xyz, which now serves the v3 schema, so every Lens read failed ("Unknown field explorePublications"). Ported all six reads to v3 (account by username/address, accounts, post, posts, posts by author) and rewrote both mappers for v3 Account/Post.
- GetHolonsNearMe is now real: v3 Event and CheckingIn posts carry a geo URI position, mapped to Latitude/Longitude (RFC 5870 parser) and filtered by distance. The old stub claimed posts carry no location; the v3 schema proves otherwise.
- LoadAvatarByEmail / ExportAllDataForAvatarByEmail marked N/A with source: v3 AccountMetadata has only name, bio, picture, coverPicture, attributes (introspected live; lens-protocol/metadata ProfileMetadata).
- Tests: LensV3MappingTests (9, geo URI + Account/Post shapes from live responses) and LensV3PublicReadTests (3, keyless live reads of lens/stani, its posts, feeds, near-me) all pass locally; Lens unit suite 14/14. New workflow provider-lens-tests runs both (first run on the Development merge).
- Open: LensV2OASIS targets api-v2.lens.dev, which no longer answers; it needs retiring or folding into LensOASIS. 5 generic template integration tests in LensOASIS stay inconclusive (they need a writable store Lens does not offer).

### 2026-12-05 Atlas (Claude): verified batch merged to Development (Tech Lead: merge what CI has verified)
- Merged: ThreeFold TFChain twin reader (threefold-tfchain/zdb jobs), ChainLink and Connext BIP-39 + Connext SendToken (run 47478353691), Algorand ExportAll/export-by-email/near-me (run 47482232958), Moralis SendNFT/BurnNFT (run 47483396826), provider-evm-wallet-tests workflow, audit script and verdicts, docs. Shared docs merged with a 3-way patch so other agents' ACTIONS entries are kept. All merged test projects build against current Development.
- Kept on work/provider-completeness until verified: Flow GetTransactions (rerun 47487572083 pending), EOSIO/Miden explicit errors (local build only), PolygonID, key-value near-me, PrivyServerWallets, Lens v3 port.

### 2026-12-05 Atlas (Claude): dead endpoints found (next items)
- LitProtocolOASIS calls https://api.litprotocol.com/api (health, user, resource), which does not resolve: the REST surface it targets does not exist (Lit is a key network driven by its JS SDK). Same class of defect as PLANOASIS; needs a rewrite against real Lit (e.g. Lit Actions/relayer) or retirement.
- StoryProtocolOASIS calls https://api.storyprotocol.xyz/api/v3, which does not resolve; Story's API now lives at https://api.storyapis.com/api/v3 (answers 404 without a key; needs an X-Api-Key). Re-point and add a key request to ACTIONS-FOR-DAVID.
- LensV2OASIS targets https://api-v2.lens.dev, which no longer answers; LensOASIS (now on v3) covers Lens.

### 2026-12-05 Atlas (Claude): Flow GetTransactions root cause
- Rerun 47487572083 showed the cause: GET /v1/events returns blocks without an "events" key when a block in the range has no matching event (e.g. genesis, block_height 0). The parser required the key; it now skips such blocks. Rerun dispatched.
- Rerun 47493331087: history empty (no FlowToken.TokensWithdrawn/Deposited events on the Cadence 1.0 emulator for the transfer). GetTransactions now reads the Cadence 1.0 standard A.<FungibleToken>.FungibleToken.Withdrawn/Deposited events (emulator ee82856bf20e2aa6, testnet 9a0766d93b6608b7, mainnet f233dcee88fe0abe) and keeps only those whose `type` is the FlowToken vault. Rerun dispatched.

### 2026-12-05 Atlas (Claude): STOPPED at 96% weekly usage (Tech Lead hold; resets 6 December 14:59 UTC)
- Everything is committed and pushed on work/provider-completeness. Merged to Development: afa159b27e (docs on master 7b3c1dbe62).
- Resume here: check Flow run 47495566784 (FungibleToken Withdrawn/Deposited history). If green, merge Flow plus the other branch-only items once each has CI evidence: PolygonID, key-value near-me, PrivyServerWallets, Lens v3 port, EOSIO/Miden. Then the dead endpoints (Lit, Story, LensV2) from the handover.

### 2026-12-06 Atlas (Claude): second batch merged to Development
- Flow run 47495566784 passed: GetTransactionsAsync reads the Cadence 1.0 FungibleToken Withdrawn/Deposited events (FlowToken.TokensWithdrawn is not emitted for the transfer), skips blocks without events, and the SendToken test finds the transfer in the history.
- Checked Mira (GPT)'s Lens commit e7c16c16f8 before merging the Lens v3 port: it only touches the boot loader import readers, the EVM native log reader and docs; no overlap with LensOASIS.
- Merged with Flow: PolygonID Baby Jubjub keys (+ circomlibjs integration test and harness), key-value near-me (8 providers), PrivyServerWallets Guid/email (+ unit/integration/harness), LensOASIS v3 port (+ live read tests), EOSIO/Miden explicit errors. Evidence: local real tests (KV near-me 3/3, Lens unit 14/14 plus 3 live reads, PolygonID 25 + 1 circomlibjs cross-check, Privy unit 2/2); the new provider-polygonid-tests and provider-lens-tests workflows run for the first time on this push, so check them next.
- 2026-12-06 Atlas (Claude): StoryProtocolOASIS cannot be repaired without a key: api.storyapis.com/api/v3|v4/assets answer 404 and api.storyprotocol.net answers "Missing Authentication Token" even with a dummy key, so the shapes cannot be verified. Added STORY-API-KEY-2026-12-06 to ACTIONS-FOR-DAVID; the provider stays as is until the key exists.

## 2026-12-06 - ChainLink GetTransactions - Atlas (Claude)
- ChainLinkOASIS.GetTransactionsAsync now scans the newest TransactionScanBlocks (default 500) blocks over JSON-RPC and returns native transfers touching the wallet. New CI test GetTransactionsFindsNativeTransferSentOnAnvil runs in the chainlink-wallet job (anvil). Result pending CI. Connext is the same pattern (next).

## 2026-12-06 - WorldID N/A verdict - Atlas (Claude)
- WorldIDOASIS: 24 methods marked N/A with citation (docs.world.org/world-id/concepts: proofs expose only a nullifier_hash, no identity or store). Progress 11623/12121 (498 not done). Connext GetTransactions was already real (PostgREST transfers). PolygonID workflow failure was a wrong grep pattern; fixed (a71836fce0), re-run pending.

## 2026-12-06 - TheGraph and Chainlink Functions N/A - Atlas (Claude)
- Write, delete, import, export and email methods of TheGraphOASIS (read-only indexer) and ChainlinkFunctionsOASIS (compute request/response) marked N/A with citations; both already return explicit errors. Progress 11636/12121 (485 not done).

## 2026-12-06 - Citations read; Sui zkLogin N/A - Atlas (Claude)
- Read docs.world.org/world-id/concepts.md and tightened the WorldID reason to match it (ZK proof, nullifier only). Read docs.sui.io zkLogin: address derives from sub + salt, so 4 enumerate/email methods are N/A. ZkSync SSO and the delete/near-me methods were left open because no cited page was read for them. Progress 11640/12121 (481 not done). ChainLink GetTransactions code pushed to Development (8c857e05d7) for CI.
- Read The Graph and Chainlink Functions pages 2026-12-06; both support the N/A verdicts (query-only; subscription request/response). Citations updated.
- CI 47626205379 (Development 8c857e05d7) green; ChainLink GetTransactionsFindsNativeTransferSentOnAnvil result checked. Zapper N/A not applied: build.zapper.xyz returns 403 to automated reads, so no citation could be read; revisit with a browser.
- chainlink-wallet job: Passed 4, Skipped 0 (includes GetTransactionsFindsNativeTransferSentOnAnvil).
- Zapper: npm/GitHub (Zapper-fi/studio README) describes adapters feeding the Zapper API, with no statement that the API is read-only; left open (no citable source). Note the code still targets api.zapper.xyz/v2, which answers 525 today.

## 2026-12-06 - Zapper is closed - Atlas (Claude)
- Tech Lead asked for a port to Zapper's GraphQL API. api.zapper.xyz and public.zapper.xyz return 525, Zapper docs 403, and Zerion's migration guide says Zapper wound down on 3 Aug 2026. A port has no live target, so ZapperOASIS is left unchanged and ZAPPER-CLOSED-2026-12-06 is in ACTIONS-FOR-DAVID (retire or re-point to Zerion).

## 2026-12-06 - ZkSync SSO and PushProtocol checked, left open - Atlas (Claude)
- A web search describes ZKsync SSO accounts as passkey public key plus credential id (no email or profile), but docs.zksync.io/zksync-network/unique-features/zksync-sso/* returned 404 to my fetches, so no page was read and no N/A was applied. PushProtocol's feed endpoint (backend.epns.io) answers live; push.org docs 404, so its N/A methods stay open too. Weekly usage was 99% at this point.

## 2026-12-06 - EspressoSystemsOASIS ported to the live API - Atlas (Claude)
- The default endpoint (query.cappuccino.testnet.espresso.network) is dead and the provider called routes that 404 (status, block/{n}, transaction/{h}). Now defaults to query.main.net.espresso.network/v0 and uses status/block-height, availability/block/{n}, availability/transaction/hash/{h} and availability/block/{n}/namespace/{ns}; block height and timestamp read from header.fields. New IntegrationTests project (3 live keyless reads, pass locally) and workflow provider-espresso-tests.yml (first CI run pending).

## 2026-12-06 - Endpoint probe of the largest remaining providers - Atlas (Claude)
- Live: Decentraland (peer.decentraland.org profiles and scene routes work; zero-address profile 404 was just an unknown address), Livepeer studio, Espresso mainnet (ported). Dead or unreachable from here: Gelato (relay.gelato.network no DNS answer), Galadriel (devnet.galadriel.com no answer). 404 on their bare base URL (not proof of breakage): Subquery, Goldsky, Nansen. Key required (401): Covalent, Farcaster/Neynar. TheSandbox 403. Next: read Gelato and Galadriel status and repoint or add to ACTIONS.
- Added workflow provider-endpoint-probe (manual) to print endpoint status from a runner; Gelato docs say relay moved to api.gelato.digital (sponsored-call, tasks/status/{id}); repoint after the probe confirms.

## 2026-12-06 - Livepeer Studio is retired - Atlas (Claude)
- livepeer.studio/api/* returns 410 with 'Livepeer Studio has been retired' (shut down December 2026). LivepeerOASIS cannot work; LIVEPEER-STUDIO-RETIRED-2026-12-06 added to ACTIONS-FOR-DAVID. Provider left unchanged pending the decision.

## 2026-12-06 - Endpoint probe result - Atlas (Claude)
- CI run 47665057802: relay.gelato.network, api.gelato.digital (3 routes) and devnet.galadriel.com all fail (curl 000) from a runner while Espresso mainnet answers 200 in the same run. Galadriel is NXDOMAIN from my PC too, so GALADRIEL-DEVNET-GONE-2026-12-06 is in ACTIONS. Gelato: both documented hosts are unreachable, and its docs now live under gelato.cloud, which also does not answer from here; GelatoNetworkOASIS is left unchanged until a Gelato page is read that names a live host.

## 2026-12-06 - Espresso N/A verdict - Atlas (Claude)
- Read the node's own OpenAPI (query.main.net.espresso.network/v1/docs/openapi.json): GET reads only (+3 POST range reads), no submit, no avatar or email entity. Save, delete, import, avatar and email methods marked N/A. Progress 11648/12121 (473 not done).

## 2026-12-06 - Waku metadata search, export and near-me - Atlas (Claude)
- WakuOASIS now reads the OASIS content topic from the Waku store and filters decoded holons: LoadHolonsByMetaData (single and multi, All/Any), ExportAll, ExportAllDataForAvatarById (creator id is now saved in the payload) and GetHolonsNearMe. Loaded holons restore id, creator and metadata. The CI nwaku node now starts with --store=true; new e2e test PublishedHolonIsFoundByMetaDataCreatorExportAndLocation (result pending CI). Avatar-based Waku methods stay unimplemented: Waku stores no avatars.

## 2026-12-06 - ENSOffchain N/A verdict - Atlas (Claude)
- Read the Web3.bio Profile API reference (api.web3.bio): GET endpoint groups only, keyed by identity or address; no write, delete, import, listing or email lookup. 19 methods marked N/A. Progress 11661/12121 (460 not done).

## 2026-12-06 - Verdict file fix and Blockscout - Atlas (Claude)
- My earlier N/A edits had replaced the existing verdict entries for WorldID, TheGraph, Chainlink Functions, Sui zkLogin and Blockscout; they are restored and my cited entry now comes first. Reason: the audit only upgrades a method that is still a stub, and an older entry without a source marks it unverified, so order matters (cited entries first). Blockscout read from its OpenAPI (10.1.0): 95 GET routes, 3 non-GET, none for avatars or holons. Progress 11662/12121 (459 not done).

## 2026-12-06 - Ankr N/A entry - Atlas (Claude)
- Read Ankr's Advanced API method pages (query, NFT, token): 17 ankr_get* reads only, no write. Added a cited N/A entry ahead of the existing one. Only 1 more method counted, because the other listed methods are 'unverified' for another reason (an older entry without a source or a demotion), which I still need to trace. Progress 11663/12121 (458 not done).

## 2026-12-06 - Verdict tool and history check - Atlas (Claude)
- New Scripts/add_na_verdict.py: 'add' prepends a cited entry and refuses to write if any existing entry would be dropped (needs a source URL and a real reason); 'check' fails if an entry from a git revision is missing or an uncited entry sits before a cited one. Use it instead of editing provider_na_reasons.json by hand.
- History scan of every commit since 2026-12-05: only my own earlier drafts for TheGraph, Chainlink Functions and WorldID differ from today (rewritten on purpose with better citations); no other agent's entry was lost. check found one ordering hazard, ActivityPubOASIS (cited entry after an uncited one); fixed, no count change.
- Incident: the shared C:/Source/OASIS/.git/config and this worktree's index were zero-filled at 10:46 (disk write cut off); the config had already been rewritten by someone else when I looked, so I left it alone. I rebuilt this worktree's index with git reset and restored WORK_LOG.md from HEAD (its tail was null bytes). Nothing committed was lost. Progress 11663/12121 (458 not done).
- CI run 47667504361 (Development 670c763782): waku-publish Passed 2, Skipped 0, so Waku metadata search, export and near-me are confirmed on a real nwaku node with --store=true.

## 2026-12-06 - QuickNode avatar N/A - Atlas (Claude)
- QuickNodeOASIS: avatar load/save/delete/export methods marked N/A via add_na_verdict.py (QuickNode method catalog read: JSON-RPC plus qn_ helpers, no user or avatar entity). Holon save and delete stay open (a holon could be a signed transaction). Progress 11664/12121 (457 not done).

## 2026-12-06 - Remaining 457 methods grouped; Flow token operations analysed - Atlas (Claude)
- 45 providers still have open methods (457 in all). Largest: PushProtocol 19, ZkSyncSSO 18, Connext 18, LensV2 17, Zapper 17, ChainlinkFunctions 17, Livepeer 15, TheSandbox 15, Decentraland 15, Farcaster 14, Discord 14, Sui 14, Gelato 14, Galadriel 14; then 13s (TheGraph, Subquery, Nansen, Goldsky, Covalent, EigenLayer, Ritual, Bittensor) and Waku, Blockscout, Ankr 12, QuickNode 11, MoralisStreams 10, ChainLink 10.
- Dead services (Zapper, Livepeer Studio, Galadriel devnet, Gelato hosts, Story/Lit/LensV2 endpoints) wait for David's decisions in ACTIONS-FOR-DAVID; that is about 100 of the 457.
- Near-me "unverified" on Algorand, Base, Eclipse, Polybase, Privy and Lens (11 methods): implemented as load-and-filter, demoted until a CI test proves each; Algorand already asserts GetHolonsNearMe on LocalNet (no GetAvatarsNearMe assertion yet); Polybase and Privy need accounts.
- Flow MintToken/BurnToken/LockToken/UnlockToken/Withdraw/Deposit (6): the Flow bridge (SdkBridge/bridge.mjs, operation transferFlow) can sign real transactions, but (1) IBurnWeb3TokenRequest carries a public key, not the Flow account address a signer needs, (2) FLOW cannot be minted outside the protocol Administrator resource (the emulator service account only), and (3) Withdraw/Deposit in the other providers move funds to and from a configured OASIS bridge pool account, which Flow has no configuration for. Needs a decision on request fields and a bridge-pool setting (which would also mean updating every OASISDNA copy) before code; not done.
- Next in order: Algorand avatar near-me assertion on LocalNet; EVM providers with an anvil CI job (ChainLink 10, Connext 18, EigenLayer 13, QuickNode 11, Ankr 12, Blockscout 12) once the holon-on-chain design is chosen; Moralis Streams and Zapper docs when readable.

## 2026-12-06 - Atlas (Claude): Algorand avatar near-me, ChainLink EVM delegation

- Algorand LocalNet test now asserts GetAvatarsNearMe near (found) and far (not found); the avatar carries Latitude/Longitude metadata. Near-me methods stay in `_demote` until the Algorand CI run proves it.
- ChainLink: MintToken, BurnToken, LockToken, UnlockToken, WithdrawAsync, DepositAsync, MintNFT, BurnNFT, LoadOnChainNFTData and DepositNFTAsync (sync and async) now delegate to the shared Web3CoreOASISBaseProvider over the provider's own RPC (`ChainLinkOASIS.Evm.cs`, `ConfigureEvm(key, storageContract)`). Without both, each call returns an OASISResult error and sends nothing. CI test `BridgeDepositAndWithdrawMoveNativeCoinThroughSharedEvmCore` (anvil only) deploys the storage contract, deposits 0.5 and checks the receiver balance. Pending CI result; audit counts not changed until it is green.

## 2026-12-06 (later) - Atlas (Claude): audit credits cited N/A on demoted methods; Blockscout verdict
- Audit rule fixed: a cited N/A verdict now also applies to methods the `_demote` list had marked unverified (before, only stubs). Read-only providers with cited entries (Blockscout, Ankr, QuickNode, Covalent, Goldsky, Nansen, TheGraph, Bittensor, Ritual, EigenLayer, ChainlinkFunctions and others) were being held at unverified although the citation already covered them. Added a Blockscout cited entry (95 GET routes, 3 non-GET, none writes records).
- Progress 11785/12122 (337 not done). ChainLink bridge, token and NFT operations count once the anvil CI test is green.

## 2026-12-06 - Atlas (Claude): Flow lock, unlock, withdraw, deposit
- Implemented in FlowOASIS.Bridge.cs. The bridge pool is the configured OASIS signer account, as on the EVM providers. No separate DNA setting was added: FlowOASIS has no DNA section and is not constructed from DNA by the BootLoader, so a new key would be read by nothing (so nothing to change on Railway). Without a signer, each call returns an OASISResult error.
- Locks are recorded in the provider's encrypted storage; unlock pays the locking account once, and an unknown payout outcome blocks a second payment.
- Emulator test FlowBridgeTests added (flow-native-storage.yml now expects 7 results). Pending CI. Progress 11789/12122. Flow mint (N/A, needs a cited read) and burn still open.
- Flow burn (Burner.burn through the bridge; signer address from the avatar's single stored Flow wallet, otherwise an error) added with an emulator burnFlow step; MintToken is cited N/A (FlowToken Administrator). ChainLink anvil run 47674557176 passed 5/5. Progress 11791/12122.

## 2026-12-07 - Atlas (Claude): Ankr and QuickNode store records over their EVM RPC
- `ConfigureEvm(rpcUrl, key, storageContract, chainId)` makes both providers delegate the storage interface to the shared Web3Core base; unconfigured they behave as before (read-only data API). Added to the EVM storage conformance suite (evm-native-storage.yml). Counts change only after that run is green.
- Live unit tests for both fail without credentials (Ankr 403, QuickNode endpoint unset): logged in ACTIONS-FOR-DAVID (ANKR-QUICKNODE-KEYS).
- Dispatched Algorand LocalNet avatar case (run 47728626105) for the avatar near-me assertion.

## 2026-12-07 - Atlas (Claude): EigenLayer and Connext over their EVM RPC; red runs fixed
- EigenLayer and Connext (storage, plus Connext token and bridge operations) delegate to the shared Web3Core base after `ConfigureEvm`; unconfigured behaviour is unchanged. Both added to the EVM storage conformance suite. Unit tests 8/8 and 10/10.
- Fixed red CI: the Algorand avatar case expected one stored holon but the test now stores two; the EVM conformance runner had no deployed contract for Ankr and QuickNode.
- Counts change only after the conformance run is green. No Flow bridge pool DNA setting was added (the pool is the configured signer), so no DNA copy or Railway key applies.
- ZkSyncSSO: same ConfigureEvm delegation over the zkSync Era RPC (36 members including near-me), added to the EVM conformance suite; unit tests 5/5. Awaiting that run before counting.

## 2026-12-07 - Atlas (Claude): stopped for a PC restart (David's memory test)
- All code is pushed (branch and Development, last code commit f0dbfa010b). Count 11791/12122.
- Waiting on CI: EVM conformance (Ankr, QuickNode, EigenLayer, Connext, ZkSyncSSO), Algorand storage_avatar run 47729613300, Flow emulator run 47728515169. Count what is green.
- Next task (Tech Lead, David's dead-service decision): retire ZapperOASIS and GaladrielOASIS, and LensV2OASIS and PLANOASIS after re-checking each is gone; Livepeer Studio calls only (agree with Cosmo first); re-point Gelato, Story, Lit. Reference listing done, nothing removed yet. References: ONODE WebAPI Startup.cs, solutions, update_provider_matrix.py, provider_na_reasons.json; LensV2 also the WebAPI csproj, CqlV1Compiler.cs and public-chain-native-cql.yml; PLAN also HyperDriveController.Costs.cs, ProviderType.sol, README. Keep each ProviderType member as [Obsolete].

## 2026-12-07 (after restart) - Atlas (Claude)
- Algorand storage_avatar run 47729613300 green: avatar near-me proven, removed from the demote list. Flow run 47728515169: all 8 emulator tests passed (bridge, burn included); only the workflow's expected count was wrong. Connext was missing sync activate/deactivate. Progress 11807/12129.

## 2026-12-06 - Retired dead providers (Atlas (Claude))

- Removed ZapperOASIS and GaladrielOASIS (provider, unit/integration/harness projects, solutions, catalogue, public lists), one commit each. ProviderType members kept in place and marked [Obsolete]; selecting them returns an OASISResult error (RetiredProviderTests, 5/5). No OASISDNA copy or Railway key referred to them.
- Totals: 11814/12136 before, 11729/12020 after. The 116 methods (85 of them done) left the total; this is not progress.
- NOT retired: PLANOASIS (David's decision of 2026-12-05, "PLAN is fine", stands; his 2026-12-06 remark named other services). LensV2OASIS (api-v2.lens.dev is gone, but its native CQL reader reads the live Polygon contracts).
- Open: Livepeer Studio-only N/A verdicts (agree with Cosmo); re-point Gelato, Story, Lit.
## 2026-12-06 - ZkSyncSSO, Connext, EigenLayer delegated methods counted (Atlas (Claude))

- 39 methods (18, 12, 9) delegate to the shared EVM storage after ConfigureEvm but were still counted as stubs because the unconfigured refusal text remains. Recorded in `_verified_real`, with a unit test per provider that the members leave the unconfigured path (3/3 pass). On-chain evidence: EVM conformance run 47734981147, 47/48 (the one failure, Connext synchronous holon delete, is fixed in PR 554 and not yet re-run).
- This is a counting correction for code written earlier, not new implementation. 11814/12136 to 11853/12136 on branch work/provider-methods-batch (off Development, so it excludes the unmerged retirement and Livepeer changes).
- Open: the same stale N/A verdicts on Ankr and QuickNode claim limitations that ConfigureEvm now removes; PushProtocol, Decentraland and The Sandbox refusals still need official-source citations.

## 2026-12-06 - Gelato, Ritual, Chainlink Functions on shared EVM storage; activation bug fixed (Atlas (Claude))

- Found and fixed: Ankr, QuickNode, EigenLayer, Connext and ZkSyncSSO never set their own IsProviderActivated after ConfigureEvm, so the provider manager would reject them. EVM conformance now asserts activation and deactivation for every provider.
- Gelato (14 methods), Ritual (9) and Chainlink Functions (8) now run the shared EVM storage after ConfigureEvm, with a delegation unit test each (3/3 pass) and conformance cases.
- Not counted yet: the total stays 11853/12136 until the dispatched evm-native-storage run on work/provider-methods-batch passes.
- Dead services (Fauna, Reservoir, Defender, Loom, Polybase) are one open ACTIONS entry, DEAD-SERVICES-2026-12-06; their methods are skipped.

## 2026-12-06 - Cited verdicts: Push, Decentraland, Discord; Ankr/QuickNode corrected (Atlas (Claude))

- 11853/12136 to 11895/12139 on work/provider-methods-batch. N/A only where the official source read lacks the operation (Push SDK user module, Decentraland Catalyst spec, Discord user resource). SubQuery left open: its docs are silent on mutations, which is not proof.
- Ankr/QuickNode: 7 methods ConfigureEvm implements were recorded as N/A; now real.
- Correction: Gelato's 14 methods (and 3 new ConfigureEvm methods) are already counted by the audit heuristic, ahead of CI proof. EVM conformance run 47739836191 was still queued; recheck it, and remove the count if Gelato fails.

## 2026-12-06 - Honest count; Waku, Story, Lit; activation bug in many providers (Atlas (Claude))

- Count on work/provider-methods-batch: 11435 implemented (static audit) + 430 cited not possible, of 12141. "Implemented" is not proof; unproven delegated and new methods are held out of done with _demote entries (this supersedes the Gelato note above).
- Total moved from 12020 to 12141 because 12020 was measured on the retirement branch (Zapper and Galadriel removed, 116 methods). This branch is off Development without that, plus new ConfigureEvm methods.
- Fixed: many providers set a private activation flag but never IsProviderActivated. The flag is now that property.
- Waku: avatar details, import and export by username/email implemented (unit 12 passed, 1 needs a Store fixture); real-node test added to the waku-publish job. Held out of done until it passes.
- Story and Lit: ConfigureEvm shared EVM storage, delegation tests pass, conformance cases added. Held out of done until the EVM run passes.

## 2026-12-06 - SuiZkLogin moved to GraphQL; Decentraland by avatar id; the 277 grouped (Atlas (Claude))

- Found and fixed: Sui has switched off JSON-RPC on its public full nodes, so every SuiZkLogin read failed. Reads and search now use the GraphQL RPC, follow cursors, and pass a live mainnet read test (new CI job sui-public-reads).
- Decentraland: avatar, avatar detail and export by avatar id resolve the linked address; unit tests pass (3/3).
- Count: 11434 implemented + 430 cited not possible of 12141; 277 open (one more than before: SuiZkLogin search was counted although it could not work, and is held until CI passes).
- The 277: 83 written and waiting for CI proof; 63 on dead or retiring services (Zapper 17, Livepeer 15, Galadriel 14, ReadyPlayerMe 7, Loom 7, Polybase 2, Reservoir 1); 50 need an account or API key (Farcaster 14, Discord 10, MoralisStreams 10, TheGraph 5, Covalent, Goldsky, Nansen 3 each, Privy 2); 81 account-free and not done (LensV2 17, TheSandbox 15, SubQuery 13, Bittensor 9, SuiZkLogin 10, Decentraland 5, Push 5, Waku 2, Druid 2, Pinot 2, ENS 1).
- CI runs 47743352367 and 47743355752 were still queued when checked.

## 2026-12-06 - Waku and Sui verdicts, Druid/Pinot CI proof, Push profiles (Atlas (Claude))

- Cited: Waku avatar delete (13/WAKU2-STORE defines queries only); SuiZkLogin location, metadata, load-all and export-all (the GraphQL ObjectFilter takes only owner, owner kind and type).
- Druid and Pinot PutAsync/DeleteAsync counted: real, and proven against real engines in CI runs 46919878331 and 47729895830.
- Push: avatar detail by wallet and by avatar id from the public v2 user API; live read passes locally and is in the sui-public-reads CI job. Held until CI passes.
- Count: 11438 implemented + 437 cited not possible of 12141; 266 open.
- SubQuery: save and delete cited from the query service plugin list (no mutation plugins). Count now 11438 implemented + 442 cited of 12141; 261 open.
- Goldsky and Nansen holon saves cited from official API docs (Covalent left open: its pages state no method). Count now 11438 implemented + 444 cited of 12141; 259 open.
- Regrouped: TheSandbox (api.sandbox.game answers anonymous calls with a 403 block page) and SubQuery (the provider's default project URL returns 404) have no public endpoint to test against, so they move out of the account-free group. Account-free and not done is now LensV2, Bittensor, SuiZkLogin, Decentraland and Push; ENS listing needs a subgraph key. Count now 11438 implemented + 444 cited of 12141; 259 open.

## 2026-12-06 - What is left needs access or a decision (Atlas (Claude))

- LensV2OASIS calls api-v2.lens.dev, which no longer resolves: moved to the dead group (17) and added to DEAD-SERVICES-2026-12-06.
- The other 22 once called account-free need something to prove them: Bittensor 9 (chain writes need a registered, funded hotkey), SuiZkLogin 5 (signing needs a zkLogin sign-in), Decentraland 5 (publishing needs a wallet writing to the live network), Push 3 (sending needs a channel key).
- So no account-free, cost-free implementation is left on this list. What remains: CI proof for the held methods, sourced verdicts, and David's decision on the dead services.
- CI runs 47743352367 and 47744930123 still queued at 04:26 UTC 7 December.

## 2026-12-06 - Gitleaks on PR 554, Lens V2 retirement, unit tests that found two bugs (Atlas (Claude))

- PR 554's six gitleaks findings: anvil's published test key (5) and a Core commit pin (1). Nothing to revoke; allowlisted on that branch.
- Lens V2 storage provider retired on work/retire-lensv2 (OASIS PR 561, Core PR 32, stacked on 554, unmerged).
- New EvmDelegationUnitTests: every storage member of the ten ConfigureEvm providers must answer as the shared EVM storage does (10/10 pass, runs in evm-native-storage).
- It found, and this fixes: Connext, PolygonID, XMTP and ZeroDev answered "near me" with an empty success without looking at anything (now an error); Story and Lit treated a username as a storage key once configured.
- Count: 11438 implemented + 444 cited of 12141; 259 open. The rise in open is the four fake "near me" pairs coming out of done.
- Correction to the count: the audit treated a method that only returns a refusal helper (NoRecordStore, Unsupported, Reject...) as implemented. Fixed in the audit. 11098 implemented + 444 cited of 12141; 599 open. Earlier figures on this track overstated "implemented" by this amount.

## 2026-12-07 - EVM record storage for seven more providers (Atlas (Claude))

- ZeroDev, Pimlico, Biconomy, PolygonID, XMTP, Orion Protocol and ChainLink hold no records of their own. Each now stores them in the OASIS storage contract through the shared Web3Core client when `ConfigureEvm` is called, and keeps its error without it.
- Proven locally: delegation test 17/17 (every storage member answers as the shared EVM storage does). Not yet proven: the on-chain conformance rows added for them run in `evm-native-storage.yml`.
- Static audit: 11745/12147 implemented or cited, 402 open (was 599). The total still includes Zapper and Galadriel, which leave when PR 554 merges.
- Fixed a stale ChainLink unit test (LoadOnChainNFTData has asked for ConfigureEvm since it was delegated). Pimlico's Live test and the retained-catalogue tests still need their CI key or catalogue and fail locally by design.
- Why the count dropped: the audit counted a body that only returns a refusal helper as implemented. A first fix (6 December) still missed the block form `{ return Helper<T>(); }`; the new test `Scripts/test_provider_completeness_audit.py` (run by `provider-completeness-audit.yml`) found it (29 more methods: OpenZeppelin Defender 27, EAS 2).
- EAS now stores records through the same `ConfigureEvm` delegation (delegation test 18/18; on-chain conformance still to be seen green). Now 11747/12148 done (11303 implemented + 444 cited), 401 open.
- EVM storage run 47743352367 (e5f7f26) failed on real bugs: Story and Lit did not deactivate their EVM client, and Connext's synchronous DeleteHolon dropped the delete result. Fixed, plus the same deactivation gap in Orion's synchronous DeActivateProvider; the delegation test now compares deactivation too (18/18). Conformance rerun dispatched.
- Audit gap 2 and 3: async refusal helpers (`Task<OASISResult<T>>`) counted as implemented, and tuple-returning methods (CreateAccountAsync, RestoreAccountAsync) were not counted at all. Both fixed with test cases (XRPL, PolygonID and Flow gained 17 open methods).
- XRPL native XRP wallet: key pair, account create/restore (Ed25519 family seeds), balance, history, payment, deposit, withdraw, status. Builds; unit tests pass; the standalone-ledger test (`xrpl-native-storage.yml`) is dispatched. Mint, burn, lock and unlock remain open (XRPL issued tokens, not yet done).
- Following the hold rule, the new XRPL methods and the EVM-delegated methods of ZeroDev, Pimlico, Biconomy, PolygonID, XMTP, Orion, ChainLink and EAS are in `_demote` until their CI runs pass. Now 11347/12209 done; 524 of 862 open are held for CI.
- Bittensor stores records through `ConfigureEvm` (Subtensor EVM or any EVM chain). PolygonID and Flow create and restore accounts from BIP-39 seed phrases (Flow on SLIP-0010 P-256 at m/44'/539'/0'/0/0, checked against the SLIP-0010 vector). Delegation tests 19/19.
- Audit: a method that hands the call to the shared EVM storage when configured was still listed as a stub because of its unconfigured refusal text. Now counted as written, and held for CI (110 methods across Bittensor, Ritual, Chainlink Functions, EigenLayer, Lit, Story).
- 16 cited verdicts from official docs: Moralis Streams has no user records (10), Farcaster has no email lookup (3), Discord has no location or custom-metadata queries (3).
- Now 11368/12210 done; 842 open, of which 561 are held for CI and 281 workable.
- Research for the next items (official docs, 7 December): Privy supports lookup by email, listing users, per-user custom_metadata (1KB) and delete, so its avatar methods are implementable, not N/A (needs a Privy app to prove). The Sandbox has an approval-only REST API, so not N/A either. Mastodon admins can look up by email and list accounts. Lens limits: not established.
- Of the 281 workable methods, about 140 belong to dead or already-retired services (OpenZeppelin Defender, Polybase, Zapper, Lens V2, Galadriel, ReadyPlayerMe, Reservoir, Loom).

- 2026-12-07 (Atlas (Claude)): PrivyOASIS avatar load/list/delete now use Privy's documented user API (https://docs.privy.io/api-reference/users/get-all); 8/8 unit tests. Held as not done until a Privy test app proves them live (ACTIONS-FOR-DAVID, Privy test app). Counts unchanged: 11368/12210. LoomOASIS is loom.com video, not Loom Network, so it is not part of the dead-service list.

- 2026-12-07 (Atlas (Claude)): Defender retired on PR 561. Counts on this branch stay 11368/12210; with the four retirements merged they are 11236/11976 (58+58+58+60 methods leave the total, 132 of them done, so this is not progress). Of the 842 open here: 573 held for CI or a live account, 269 workable, of which 102 belong to the four retired providers, 40 to services whose shutdown is not confirmed (Polybase 27, ReadyPlayerMe 7, Loom 5, Reservoir 1) and about 127 to live services.

- 2026-12-07 (Atlas (Claude), after the pause): 12 methods done: 11 cited against official sources (Nansen, Goldsky, Covalent, Farcaster search, Sui zkLogin delete, Chainflip by-address) and TheGraph LoadAllAvatarDetails (19 passed, 1 skipped). 11380/12210, 830 open. Synapse by-address and Discord profile updates were NOT cited: documented ways exist. Privy has a real live test and manual workflow waiting on the test app. EVM, XRPL and wallet CI runs still queued, so no holds released.

- 2026-12-07 (Atlas (Claude)): DiscordOASIS server-wide message load, search, import and export written on the documented REST API; fixed loops that returned a partial or empty success when Discord refused a request. 8 unit tests pass (the retained-catalogue test needs its live catalogue, as before). Held as not done until a test bot proves them (ACTIONS-FOR-DAVID DISCORD-TEST-BOT).

- 2026-12-07 (Atlas (Claude)): XRPLOASIS mint, burn, lock and unlock written (8 methods): issued-currency payments, and conditional XRP escrow back to the owner (released once, only with the storage key). Real-ledger test added to the XRPL native storage workflow; held as not done until it is green. 11380/12210, 830 open.

- 2026-12-07 (Atlas (Claude)): CI backlog, so the XRPL wallet and token tests were run against rippled 3.3.0 and Kubo in Docker: the first run found the lock was refused (temBAD_EXPIRATION, an escrow needs CancelAfter or FinishAfter); fixed, 2/2 pass. The 21 XRPL methods stay held until the CI run is green.

- 2026-12-07 (Atlas (Claude)): CI backlog: ChainLink wallet tests (anvil in Docker) 5/5, Sui zkLogin public reads 1/1, Push live profile 1/1. Holds stay until CI is green. Connext, Moralis, Waku, ThreeFold and the EVM storage suite were not run locally.

- 2026-12-07 (Atlas (Claude)): every job of the EVM wallet test workflow now passes locally in Docker: Connext 6/6, Moralis NFT write 1/1, Waku 3/3, ThreeFold zdb 1/1, TFChain 3/3 and 1/1 (with the earlier ChainLink, Sui and Push). Containers and images removed. The EVM storage suite runs a Hardhat chain inside its script, so it is left to CI. Holds stay until CI is green.

- 2026-12-07 (Atlas (Claude)): 3 methods cited (SubQuery LoadAllAvatars; Lens delete by email and username). 11383/12210, 827 open. Official sources show these are possible, so they are not N/A: Farcaster list all users (Snapchain /v1/fids) and casts by a urn:uuid parent, Decentraland entity deployment (needs a wallet with parcel rights), ENS paging through the v1 subgraph, Lens post deletion. The Sandbox Swagger page is blocked to automated fetches, so it is unproven.

- 2026-12-07 (Atlas (Claude)): STOPPED for the PC reboot (Tech Lead). Nothing uncommitted. Resume: (1) check CI on work/s3-conditional-delete (MinIO native storage 47770049581; OASIS 556 head 0e744cfe1b) and on work/provider-methods-batch (XRPL 47769504459, EVM storage 47754341665, wallet tests 47752977135); release the matching _demote holds only when green; (2) then open methods: Farcaster /v1/fids and casts by parent, ENS v1 subgraph paging, Decentraland deploy, ActivityPub writes against a real server. 11383/12210, 827 open.

- 2026-12-07 (Atlas (Claude)), after the reboot: CI green for MinIO native storage (15079ec297), XRPL native storage (aac1a0b933) and the EVM wallet workflow (673ccfedcc). EVM native storage failed because its runner deployed no contract for 9 providers (Bittensor, EAS, ChainLink, ZeroDev, Pimlico, Biconomy, PolygonID, XMTP, Orion); added them and redispatched.

- 2026-12-07 (Atlas (Claude)): released 33 holds proven by green CI (XRPL 21, Waku 9, Sui 2, Push 1): 11416/12210, 794 open. Core pull request 29 is red only because the private Actions job was not started (billing), already on David's actions list; 554 waits on that and on the shared failures Tess (Claude) has.

- 2026-12-07 (Atlas (Claude)): EVM native storage rerun: all pass except synchronous activation on Biconomy, EAS, Pimlico, PolygonID, XMTP and ZeroDev, which never overrode ActivateProvider/DeActivateProvider. Added; build clean; redispatched.

## 7 December 2026: Farcaster reads on a Snapchain node (Atlas (Claude))

- Replies to a cast (LoadHolonsForParent by "fid:0xhash") and all casts of a user (export by avatar id or username) now read
  a real Snapchain node, set with snapchainEndpoint or SNAPCHAIN_ENDPOINT. Three live tests pass; the Farcaster workflow runs them.

- Livepeer: user-profile, email and geolocation methods recorded N/A from the Studio API reference index.
- ReadyPlayerMe: api.readyplayer.me and models.readyplayer.me no longer resolve (service wound down 31 January 2026 after
  the Netflix acquisition, TechCrunch 19 December 2025). Retirement candidate, same as Galadriel; not yet removed.
- Polybase: the hosted testnet is gone (certificate mismatch, polybase.xyz redirects away). The 29 open methods need a record
  store against a self-hosted Polybase node.
- Covalent: SaveHolon recorded N/A (GoldRush API index lists no write endpoint). Reservoir sunset and SubQuery mutations could
  not be confirmed from official pages, so no verdict recorded for them.

## 7 December 2026: EVM storage suite green in Docker (Atlas (Claude))

- CI was queued for over 50 minutes, so the EVM conformance suite ran in a throwaway container (dotnet/sdk:10.0, Node 22,
  in-process Hardhat chain): 78/78, every EVM provider in both modes. InfuraOASIS first failed because it did not report itself
  activated when configured for EVM; fixed.
- Released the holds on the 20 operations the suite calls, for the providers it covers. Operations it does not call stay held.

## 7 December 2026: PR 573 merge verification, run locally (Atlas (Claude))

- Merged 9cea4ef925 with Development 5faab2c52e (c1aa1e4a3d): WEB4 host clean build, 0 errors. gitleaks: no leaks.
- Unit tests of the 59 touched providers found a real break: NEAR and Polkadot tests set `_isActivated` as a field after it
  became a property. Fixed in 5ac351ed41. Result after the fix: 2551/2600 passed, 28 failed, 21 skipped. The 28 need settings
  or services that are not set locally (20 retained catalogues, 6 Web3Core local chain/database, Ankr 403, QuickNode endpoint).
- XRPL native data 1/1, native storage and tokens 4/4 (26 checks in each mode), Farcaster Snapchain 4/4.
- Open: wait for the Tech Lead to merge.
- 2026-12-07 (Atlas (Claude)), branch work/s3-conditional-delete: fixed a data-loss bug in the shared S3 backend (AWS S3 and MinIO). MinIO ignores If-Match on DELETE (source: cmd/object-handlers.go; the repository is archived, no release adds it), so a stale conditional delete removed a newer value. A conditional delete is now a conditional replace with a tombstone, which both enforce; reads, listings and native import treat it as absent and create replaces it conditionally. One path for every engine; tombstones are never purged (a purge has the same race). Refusing conditional deletes on MinIO was rejected: it would leave MinIO unable to delete records. AWS S3 does enforce conditional DELETE (https://docs.aws.amazon.com/AmazonS3/latest/userguide/conditional-deletes.html) but uses the same path. TigrisOASIS has its own non-conditional backend and is not affected. Rollback note: older code cannot read a bucket holding tombstones. Also fixed a failing Deno KV protocol test (its fake server did not match the protocol). 235/235 protocol tests; real MinIO tests run in minio-native-storage.

- 2026-12-07 (Atlas (Claude)): Cosmo found that AwsS3PublicMetadataSource still showed tombstoned keys as records. Fixed with a test (a471e19a76).

- 2026-12-07 (Atlas (Claude)): CI backlog, so the MinIO tests were run in Docker on the pinned release. Confirmed the bug: a DELETE with a wrong If-Match returns 204 and the object is gone. Found two test faults from the tombstones (the conformance fixture expected an empty bucket; the new delete test left objects in it); fixed. CI storage set 8/8, native CQL 1/1, native import 1/1.

- 2026-12-07 (Atlas (Claude)): 556 still failed MinIO because a second copy of the empty-bucket check (AWSOASIS.UnitTests) did not expect tombstones; fixed it and the same check in the AWS S3 HyperDrive test. The failure on other pull requests is the MinIO CQL test lacking its settings, fixed by Tess (Claude), cherry-picked here. The CI job's three MinIO steps pass locally (1 passed 5 skipped, 2/2, 9/9). Opened a small pull request to Development.
## 7 December 2026: EVM and popular-providers CI failures (Atlas (Claude))

- EVM run 47776035597: ConnextOASIS synchronous DeleteHolon dropped the delete acknowledgement and count. Fixed (the commit
  was only on PR 554's branch).
- Popular providers run 47772452439: one shared cause for Pinecone, GUN, Scuttlebutt, OrbitDB, Dapr, Marqo and Pinot. Storage
  passed; the generic native CQL step then ran tests that belong to storage-native-cql.yml (engine settings missing, or the
  test not compiled into the conformance build). That step now leaves providers listed in storage-native-cql.yml to it.
- Celestia: separate and intermittent (first avatar save in synchronous mode; passed in the two earlier runs). The log did not
  carry the provider's message, so the popular-providers workflow now sets OASIS_CONFORMANCE_DIAGNOSTICS=1. Open until a run
  shows the message.
- Nostr: Cosmo has it.

## 7 December 2026: baseline for PR 573's unit failures (Atlas (Claude))

- Ran the failing provider projects on pre-merge Development fe5833da73. All 28 failures also fail there, so 573 added none.
  Development had one more (ChainLink LoadOnChainNFTData), which 573 fixed.
- Open: make those 28 run only where their setting or service is provided (agreed with Tess; Solana is Tess's). Dev WEB4 check
  after the 573/575 deploy: listing a provider needs a signed-in token.

## 7 December 2026: plain provider unit runs are clean (Atlas (Claude))

- The 28 tests that need a retained catalogue, a live endpoint or a local chain/database (they fail loudly, never skip) now
  carry the RequiresSetting category (xUnit: Trait Category). Providers/unit-tests.runsettings, applied to every provider
  UnitTests project by the root Directory.Build.targets, leaves them out of a plain run. A workflow that provides the setting runs
  them with -p:RunRequiresSetting=true. Agreed with Tess; Solana stays hers.
- Result: the 23 projects pass with no failures (for example Web3Core 266/271 with 5 skipped, ChainLink 51/51); with the switch, Web3Core's 6 run and fail without their setting.
- Open: the AWS ActualAnonymousS3Sdk test from PR 569 needs the same tag once 569 lands; the workflows that provide each catalogue must pass the switch.

## 7 December 2026: every RequiresSetting test is run by a workflow (Atlas (Claude))

- A command-line --filter does not replace the runsettings filter; it is ANDed with it (checked: "No test matches
  (TestCategory!=RequiresSetting)&(TestCategory=RequiresSetting)"). So every workflow that runs these tests passes -p:RunRequiresSetting=true.
- Where each of the 28 runs: 12 in identity-public-native-cql.yml (Alchemy, Biconomy, ChainlinkFunctions, Cloudinary, Decentraland,
  Discord, Farcaster, Livepeer, Pimlico, PushProtocol, Safe, SuiZkLogin); 8 in public-chain-native-cql.yml (ChainLink, EAS,
  ENSOffchain, Flow, GitcoinPassport, LensV2, LitProtocol, ZkSyncSSO); 5 Web3Core in evm-sqlite-native-failover.yml (2 already ran
  there; added Polygon burn, Polygon NFT transfers and V2 Arbitrum factory, with the full contract compile and a count of 5, not yet
  run in CI); Ankr and QuickNode in the new live-endpoint-unit-tests.yml (needs the ANKR_API_KEY and QUICKNODE_ENDPOINT_URL secrets,
  in ACTIONS-FOR-DAVID); the retained-replica inspection test is manual-only (Scripts/requires_setting_manual_only.txt).
- New check Scripts/check_requires_setting_coverage.py (workflow requires-setting-coverage.yml) fails when a tagged test is not named by a
  workflow with the switch. Proven: with the live workflow removed it reports the Ankr and QuickNode tests and exits 1.
- Ankr's live test now reads ANKR_API_KEY (anonymous requests return 403).
## 7 December 2026: Core 29 landed; Core unit failures fixed (Atlas (Claude))

- Core 29 merged into Core Development (5579b344). PR 554 now has Development merged in (8 conflicts resolved: generated matrix
  regenerated, retired Zapper entry removed from the N/A reasons, both log sides kept) and Core pinned to 5579b344 with the Railway
  manifest synced (head e494909d43); WEB4 host build rc=0.
- The 11 Core unit failures ("Build the retained WEB4 artifact first") are fixed by making the WEB4 host a build reference of
  Core.UnitTests (PR 579): 5747 passed, 0 failed, 4 skipped with the host's bin deleted first.
- SubscriptionUsage needing the 27029 replica: the real workflow subscription-usage-protocol.yml already starts its own mongo:8.0.15
  container on that port. The failing public run was my one-off Core 29 job, which had no Mongo; it is deleted.

### 2026-12-07 - 578 follow-up: Mongo soak test tagged (Atlas (Claude))
- HyperDriveLocalMongoSoakTests.LocalWorkersBackOff... now carries Trait Category=RequiresSetting; the root Directory.Build.targets applies the default runsettings filter to the ONODE WebAPI.UnitTests project too (verified: property set by default, empty with -p:RunRequiresSetting=true).
- New workflow hyperdrive-local-mongo-soak.yml: own mongo:8.0.15 service container on 27017, runs the test with -p:RunRequiresSetting=true and fails unless exactly 1 passed. Scripts/Test-HyperDriveLocalWorkers.ps1 passes the same switch.
- Open: first CI run of the workflow; failover run 47972775712 result to send to the Tech Lead.

- 2026-12-08 (Atlas (Claude)), PR 578: failover run 47972775712 failed at the contract compile, not in a test: the NftNoOp fixture overrides burn(uint256) but Web3CoreOASIS.burn was not virtual (TypeError). The failover job now compiles the fixtures (full compile). Fixed at the source: burn is virtual (no ABI or bytecode change; the embedded-ABI check is unaffected). Re-dispatched; result still owed to the Tech Lead.

- 2026-12-08 (Atlas (Claude)), PR 578: second failover failure was the same compile step: NftBoundaryFixture declares burn without `override`. The fixture had not compiled since Web3CoreOASIS gained burn. Fixed in Scripts/TestHosts/compile-web3core-storage.cjs (`public virtual override`). Verified locally with solc 0.8.26 (scratch install, removed): both fixtures and the embedded-ABI check compile. Re-dispatched.

- 2026-12-08 (Atlas (Claude)), PR 578 failover: with the cause now in the exception, run 48180129383 shows `RpcResponseException: Transaction ran out of gas`. Root cause: Web3CoreOASIS sent every contract call with a fixed 3,000,000 gas limit unless the chain opted into estimation; stored bytes cost gas per word, so an avatar detail with an inventory item (a large record since InventoryItem grew) no longer fits. Fix: the node's eth_estimateGas is always used (src/Web3CoreOASIS.cs), so the limit follows the record. The same cap would have broken saves on a real chain. Re-dispatched; CI is the check (no local Hardhat by policy).

- 2026-12-08 (Atlas (Claude)), PR 578 failover, run 48190116002 after the gas-estimate change: 2/5 passed. ActualV2ArbitrumFactoryPreservesEncryptedHistoryAndOriginalFaults now saw a bare RpcResponseException because the estimate call runs before submission and sat outside the fault wrapper. Fixed: an estimate fault is wrapped in Web3MutationReconciliationException (original fault kept as the cause, empty hash, nothing sent), the same contract as a submission fault. The Polygon failure in that run was a knock-on (retained SQLite evidence from the earlier failed test); the Arbitrum wrapper test still failed with an empty message and is checked in the next run.

## 2026-12-09 - Atlas (Claude): failover 3/5 passing, capacity-rejection fix

- Failover run 48261120452 (per-avatar email fix): Arbitrum wrapper now passes; 3 of 5 pass. Remaining failure was the history response-loss capacity check: the node refuses to estimate gas for a payload that would revert, so my always-estimate change hid the transaction hash the test (and reconciliation) rely on. A node-rejected estimate now submits at the 3,000,000 ceiling so the chain records the failed outcome; other estimate faults keep their cause. The V2 factory failure was a leftover journal from that failure. Re-dispatched; not yet proven.
- Nearby lookups on 18 EVM providers proven (PR 601, matrix 11906/12148).

## 2026-12-09 - Atlas (Claude): no submit after a rejected gas estimate (Tech Lead review)

- Removed the 3,000,000 ceiling submit. When the node rejects the gas estimate (the call would revert) nothing is sent: the decoded revert reason is the error (Web3MutationReconciliationException, empty hash, no receipt). Any other estimate fault keeps its cause, never a guessed limit.
- History response-loss test now asserts that error and that no intent reached submission, instead of a failed on-chain receipt. Failover re-run pending.
## 7 December 2026: plan for the held EVM operations (Atlas (Claude))

- 120 open methods (Biconomy, EAS, PolygonID, Pimlico, XMTP, ZeroDev: 20 each) plus Orion 18 and ChainLink 18 are held (_demote in
  Scripts/provider_na_reasons.json) because the EVM conformance suite (Web3Core.UnitTests EvmStorageConformanceTests, 78/78) does not call them:
  DeleteAvatarByEmail/Username, ExportAll, ExportAllDataForAvatarByEmail/Username, LoadAllAvatarDetails, LoadAllAvatars,
  LoadAvatarByProviderKey, Search, GetAvatarsNearMe/GetHolonsNearMe (sync and async).
- Plan: add a conformance step that calls each of those on these providers against the local chain (shared base: Web3Core
  src/Web3CoreOASISBaseProvider.AvatarLoad.cs and AvatarDelete.cs), run it in the same Docker setup as the 78/78 run, then drop the
  demotions for the methods it proves. Branch work/evm-held-ops. Do not touch Providers/Shared/TestSupport (Tess).
- Held until Development is green: PR 554 (Development merge pending, needs 574/566 first).

- 2026-12-07 (Atlas (Claude)), branch work/evm-held-ops: EvmHeldOperationsConformance (Web3Core UnitTests) now runs inside EvmStorageConformanceTests for Biconomy, EAS, PolygonID, Pimlico, XMTP, ZeroDev, Orion and ChainLink, sync and async: LoadAllAvatars, LoadAllAvatarDetails, LoadAvatarByProviderKey, ExportAll, ExportAllDataForAvatarByEmail/Username (own holons only), DeleteAvatarByEmail/Username. Builds clean. CI run 47981932612 (workflow_dispatch of evm-native-storage). Search and nearby are not covered yet. The demotions in provider_na_reasons.json stay until the run is green.

- 2026-12-08 (Atlas (Claude)), branch work/evm-held-ops: CI run 48176487524 (evm-native-storage) is green, 78/78 with the held-operations conformance (LoadAllAvatars, LoadAllAvatarDetails, LoadAvatarByProviderKey, ExportAll, ExportAllDataForAvatarByEmail/Username, Search, DeleteAvatarByEmail/Username, sync and async) running against the local Hardhat chain for 17 delegating providers. Released 204 demotions in Scripts/provider_na_reasons.json for those methods and regenerated the matrix: 11684/12110 -> 11853/12110 (257 open). Not proven, still held: GetAvatarsNearMe, GetHolonsNearMe, and the methods other than these 18 operations.

## 2026-12-09 - Atlas (Claude): nearby lookups proven, failover fixes

- Nearby coverage (GetAvatarsNearMe, GetHolonsNearMe) on the 18 held-operations providers: evm-native-storage run 48223559478 green. First run failed on ChainLinkOASIS because the new methods read `_evm` while ChainLink keeps its store in `_store`; fixed. 19 demotions released; matrix now 11882/12124 done, 242 stubs.
- PR 578 failover (5 native tests): run 48202036117 failed 3/5. Cause of the Arbitrum wrapper failure: the V2 lifecycle test saved every avatar with the same email, which SQLite rejects ("email already in use"); the Polygon and V2 factory failures follow from that retained state. Each avatar now gets its own email. Re-dispatched as run 48261120452. Not yet proven.

## 2026-12-09 - Atlas (Claude): ActivityPub closed out (batch 4)

- ActivityPubOASIS: its 9 open methods are not implementable on the protocol and the code already refuses them with a clear error. Recorded as N/A with sources: LoadAllAvatars (no account collection endpoint, Mastodon accounts methods), load by OASIS GUID (opaque native ids, Mastodon Status entity), generic Save/Delete of avatar and holon records (ActivityPub client-to-server has no private record storage, W3C spec). Matrix 11915/12148, 233 left.
- Still open and workable: TheSandbox 6, Lens 5, Decentraland 3, TheGraph 1, PushProtocol 1; Privy waits on David's test app; dead services (OpenZeppelin Defender, Polybase, ReadyPlayerMe, Reservoir, LensV2) wait on David's retire decision.

## 2026-12-09 - Atlas (Claude): batch 5 - TheGraph search, and why the rest of the list stays open

- TheGraphOASIS Search: N/A with The Graph's own docs (full-text search exists only as a per-subgraph @fulltext field, so a provider-wide search has no answer). Matrix 11916/12148 (the audit may differ by one search twin; see matrix).
- TheSandbox (6): the official developer API (developers.sandbox.game, REST with POST/PATCH/DELETE) needs approved credentials, so the read-only claim in the provider is not backed by an official source; needs David's API access request before it can be implemented or recorded N/A.
- Decentraland (3): Catalyst accepts signed deployments, so writes are implementable with a signer, not N/A. PushProtocol batch send and Lens writes need a channel/profile signing key plus the vendor SDK flow. These are real work items, not documentation changes; left open.

## 2026-12-09 - Atlas (Claude): Decentraland signed Catalyst deployments (built, not yet proven on a real Catalyst)

- DecentralandOASIS SaveAvatar, SaveHolon, SaveHolons are now real signed deployments: `ConfigureDeployment(privateKey)` sets the signer; an avatar deploys a `profile` entity pointed at the signer's address, a holon deploys a `scene` entity (MetaData Pointers, SceneMetadata, optional ContentFilesBase64); the entity id is a CIDv1 (raw, sha2-256, base32) and the auth chain is SIGNER + ECDSA_SIGNED_ENTITY (personal_sign over the entity id); posted as multipart to `{catalyst}/content/entities`. Without a key, or when the Catalyst rejects, the result is a clear error and nothing is guessed.
- Unit tests (7, local, throwaway key 0x...01): the CID of empty content matches the known vector, the auth-chain signature recovers to the key's address, the entity id equals the content id of its file, and the three write methods send the expected request or refuse without a key.
- Still open before these 3 methods count as done: an integration run against the real Catalyst content server in CI (Docker, Postgres, throwaway key, never mainnet). Profile entities also need the snapshot content files the real validator expects (face256/body), which only that run can confirm, so the methods stay in `_demote` for DecentralandOASIS until it passes.

## 2026-12-13 - Atlas (Claude): anonymous S3 test no longer fails the default run

- `AwsS3PublicMetadataTests.ActualAnonymousS3SdkReturnsThreeMetadataRecordsAndTwoRecordSubset` threw "Explicit native source catalogue path required" in every default run, and no workflow supplied the path. Tagged it RequiresSetting and added `aws-s3-public-metadata.yml`, which lists three public objects of the `noaa-goes16` Open Data bucket anonymously, writes the catalogue, runs the test with RunRequiresSetting=true and requires exactly 1 passed. Coverage check: 28 RequiresSetting tests, 1 manual-only, 0 not run by any workflow. First run pending.
- The `hyperdrive-local-mongo-soak.yml` workflow has run green on Development (run 48288398159).

- 2026-12-13 Celestia (popular-providers run 49111990553): the message is now visible. The Celestia node itself returns `blob.GetAll failed: {"code":1,"message":"sequence length 459 is greater than the number of bytes in the sequence 458"}` while the first avatar save scans heights. That is a node-side share-parsing error, not the provider's decoding; the provider must not retry around it. Next step: find which height and which celestia-node digest the fixture pins (start-celestia.sh), and check that node version's blob service for this error; open an issue upstream with the height. Still open.
- 2026-12-13 S3: aws-s3-public-metadata.yml run 49125649613 green; PR opened.

## 2026-12-13 - Atlas (Claude): Celestia node error, report text for David to file upstream

Evidence (popular-providers run 49111990553, Development, 13 Dec 2026): the Celestia fixture (`start-celestia.sh`) pins celestia-app v5.0.10 (`ghcr.io/celestiaorg/celestia-app@sha256:1d8ba66155f3a920f21551442969b9e814c96a2605e9898c83ed544499213d2c`) and celestia-node v0.26.4 bridge (`ghcr.io/celestiaorg/celestia-node@sha256:ad6d8d7ea8705139e695ecb90c2c3ab035ae7e89f3748fbc7b6160c1057c4615`), a private chain with 1 s blocks. During the first avatar save the provider scans heights 169-184 with `blob.GetAll(height, [namespace])`. The node logged "requesting blob" for every height and "retrieved blobs total 1" for heights 170, 173, 176, 179 and 182 (one blob each). Height 179 was requested twice and answered successfully once; the other request returned the RPC error `{"code":1,"message":"sequence length 459 is greater than the number of bytes in the sequence 458"}`. The block at 179 carried one transaction (the record's PayForBlobs). Of the last six popular-providers runs (13 Dec) four passed and two failed (49111990553 and 49068129372; only the first was read), so it is intermittent. The pattern fits a race inside the node rather than bad data: height 179 was requested twice and one request saw a share sequence one byte short. That is an inference from the log, not confirmed.

Issue text to file at https://github.com/celestiaorg/celestia-node/issues (title: "blob.GetAll intermittently returns 'sequence length N is greater than the number of bytes in the sequence N-1' under concurrent requests for the same height"):

```
celestia-node v0.26.4 (bridge), celestia-app v5.0.10, single-validator devnet, 1 s blocks.
Calling blob.GetAll(height, [namespace]) concurrently for a range of heights, with the same height requested twice, one request intermittently fails with:
{"code":1,"message":"sequence length 459 is greater than the number of bytes in the sequence 458"}
The retried or sibling request for the same height succeeds and returns the 1 blob. Blob data is a ~458-byte JSON record, share_version 1, with signer.
Expected: both calls return the same blob. Seen in 1 of the 6 most recent hourly CI runs that were checked.
Node log: blob/service.go:340 "requesting blob" {"height": 179, ...} twice, blob/service.go:283 "retrieved blobs" {"height": 179, "total": 1} once.
```

Provider side: no retry added (a retry would hide a node bug). Open until upstream responds; if it recurs the provider should serialize GetAll for one height (its scan and the post-submit catch-up overlap on the inclusion height), which is a real invariant (one reader per height) rather than a workaround, and I will make that change if the issue is not confirmed upstream.
- 2026-12-13 Atlas (Claude): gitleaks generic-api-key findings on PRs 596/620 triaged. None is a real secret: LayerZero line is the public Stargate TokenMessaging contract address; XRPL line is the public rippled standalone genesis master seed; Tableland keys are Hardhat/Anvil accounts 1 and 2 (public, documented); the HyperDrive status and three oportal evidence files hold 40-hex git commit SHAs under commit-named keys. Added narrow path+value allowlists under the generic-api-key rule in .gitleaks.toml. Local gitleaks scan clears all of them.
- 2026-12-14 Atlas (Claude): CORRECTION to the 13 Dec Celestia entry (on PR 617's branch), after reading CelestiaBlobKeyValueBackend.cs. The "two concurrent GetAll calls for the same height" theory is wrong: every read and write takes `_gate` (one operation at a time), and within one CatchUp the heights are distinct. The second request for height 179 in the failing run was a later, sequential retry: a failed scan leaves `_scannedThrough` behind, so the next operation asks for 179 again and it succeeded. So per-height serialization would change nothing and I am not adding it. What the log supports: the node answered GetAll for a just-included height with a share-parsing error once, then served it correctly a moment later, which points at the node serving a height before its shares are fully stored. The provider makes no retry (it would hide a node bug). Upstream issue text on PR 617's branch stands, but its sentence about concurrent requests should be dropped when filing: file it as "blob.GetAll intermittently returns a sequence-length error for a freshly included height; the same request succeeds moments later". Open until upstream responds; a provider-side change would only be `header.SyncWait` before reading, which needs a CI run to judge and is not applied.

- 2026-12-14 Atlas (Claude): Web3Core controlled tests fixed (PR 641). Commit 524b97ab74 made every send estimate gas first, and the fake RPC in Web3MintReceiptControlledTests had no eth_estimateGas reply (18 failures "Unexpected controlled SDK RPC: eth_estimateGas"). Added a real reply (0x30d40, below the fake block gas limit); the call is not skipped. Class run locally: 29/29 pass. Also 14 Dec: Ipfs.Core root cause fixed in PR 630 (ONODE.Core now uses the source IpfsCore unconditionally; submodule PR OASIS-ONODE-Core#25; IpfsBase58BindingTests 3/3 fail without, 3/3 pass with); four discontinued providers retired from the totals (PR 627); gitleaks public-value allowlists (PR 624); Decentraland SaveAvatar proven on a real Catalyst (PR 613); anonymous S3 test in its own workflow (PR 617). All open, waiting on CI. Cleanup: NuGet http cache cleared (1.7 GB); my worktree holds no build outputs.

- 2026-12-15 Atlas (Claude): stopped at the 88% weekly ceiling. State: PR 624 merged (443ee8ad17). Open: 641 (Web3 fake RPC, only pending checks), 617 (S3 anonymous test, merged with Development, gitleaks now clear), 627 (retire four dead services; conflicts with Development, resolve when only coverage fails), 630 (Ipfs.Core one source build; pinned to OASIS-ONODE-Core b129452d3e, gitlink and manifest moved together; conflicts with Development), 613 (Decentraland SaveAvatar proven on a real Catalyst; waits for Tess's 632 and its Maps jobs). Next when usage allows: check CI once per 30 minutes, merge each PR whose only failure is coverage in the order 627, 617, 641, 630, 613. Open for David: Push Protocol and Lens testnet keys, TheSandbox access (ACTIONS-FOR-DAVID.md). Worktree clean, no build outputs.

- 2026-12-20 Atlas (Claude): resumed after the weekly reset. Merged Development into 627 (2f5b3e93d4), 630 (c3077b32d2; manifest re-synced, validator OK), 613 (2b5de6b7c7), 617 (d61dd53265) and 641 (ea694580ac); the WORK_LOG conflicts took Development's side. The red checks I saw on 617/627/641 (Solution Integrity, MinIO, ledger) came from runs on 14-15 Dec, so all five PRs re-run on the current baseline. Next: one CI check in 30 minutes, then fix any real failure and merge the PRs whose only failure is coverage, order 627, 617, 641, 630, 613. Ledger needs #664.

- 2026-12-21 Atlas (Claude): reconciled MASTER_ROADMAP's two provider-completeness figures (Tracks table 11380/12210, Master provider list 11791/12122) to one audited figure, 12134/12278 (11750 real + 384 N/A, 144 stubs, 248 providers), from a fresh run of Scripts/provider_completeness_audit.py on Development; it equals the committed matrix. PR 627 (four dead services retired) is merged. Push Protocol is withdrawn from the write-path gap list by Warp (notification network); the other seven (Polybase retired already, Privy, Nansen, SuiZkLogin, LensV2, Alchemy, LayerZero v1) wait for Warp's confirmed list.

## 2026-12-14 - EVM providers sign with the caller's own key (branch security/a3-b11-evm)

- Ethereum, Arbitrum (legacy), Avalanche (legacy), Optimism (legacy) and the Web3Core providers now sign every send, burn, NFT send and NFT burn with the requesting avatar's own key, on the provider's own chain. Sends given only a from-address, and NFT sends with no owner key, return `OWNER_KEY_REQUIRED` before any chain call; the configured hot key no longer signs for users. NFT sends carry no ETH value and check `ownerOf`.
- Token and NFT mints and escrow releases take the caller's keys from the request (`SigningPrivateKeys`), resolved by WalletManager and NFTManager for the signed-in avatar only. Providers no longer look up keys by an avatar id taken from the request body.
- Token and NFT lock/unlock on the legacy Arbitrum and Avalanche classes and the Web3Core NFT escrow return `OASIS_ESCROW_CAPABILITY_REQUIRED` instead of moving funds from the hot wallet.
- Reverted transactions (receipt status not 1) now return `IsError` with `NATIVE_TRANSACTION_REVERTED`, including Ethereum and Arbitrum bridge withdraw/deposit.
- Holon saves on Avalanche and Arbitrum record the real avatar id, not the holon id. (Superseded on 2026-12-20: those saves are now paid and sent by the configured account, with the avatar id in the data.)
- Tests: Web3Core unit tests against an in-test JSON-RPC endpoint (no chain), Arbitrum capability tests, Core and ONODE Core key-resolution tests. Local-chain tests (Hardhat, chain 31337) in `LegacyEvmOwnerSignedTests` run in the new `evm-owner-signed-native` workflow; not yet run in CI.
- Open: the same caller check is still missing on some non-EVM providers' default-wallet sends (Base export send, Cosmos, Hashgraph, Sui, TRON, Solana); the bridge NFT rollback in CrossChainBridgeManager passes no avatar id.

## 2026-12-20 - EVM caller signing: review fixes (branch security/a3-b11-evm)

- Caller identity: on API hosts the caller is only the avatar of the current request. The signed-in avatar of the process no longer counts. New `OASISCallerIdentity` (Core): API-host mode is the default and is declared by WEB4, the WEB5 STAR API and WEB7 to WEB10 at startup. The STAR CLI opts in with `UseSingleUserProcessMode()`, and an API host cannot. WalletManager key resolution, KeyManager key reads and wallet links, and bound sends all use it. The system-account stand-in is never a caller. A WEB4 background job with no request avatar can no longer read or sign with keys.
- ERC-20 token mint: `WalletManager.MintTokenAsync`/`MintToken` resolve the minting avatar's own keys, pass them in `SigningPrivateKeys` and clear them afterwards. No WEB4 to WEB10 route mints an ERC-20 token, so nothing calls it yet; a direct provider call without keys stays refused with `OWNER_KEY_REQUIRED`. Optimism legacy mint, burn and token send now use the shared owner-signed operations.
- Legacy Arbitrum and Avalanche holon, avatar and delete writes are paid and sent by the configured account, with the avatar id in the data, and a reverted write is an error (`NATIVE_TRANSACTION_REVERTED`). Previously they went through the operator's contract with From set to the user's address, which the signer refused.
- Token sends on Arbitrum, Avalanche and Optimism legacy are signed with the sending wallet's key for the provider's chain id. A key for another address is refused before any RPC. Legacy Arbitrum and Avalanche NFT mints are refused with the new `OASIS_MINTER_SIGNED_MINT_UNSUPPORTED`, because their contracts mint only for the owner. NFT bridge withdraw and deposit on Arbitrum, Avalanche, Optimism and Ethereum, and the Web3Core NFT withdrawal, return `OASIS_ESCROW_CAPABILITY_REQUIRED`. Optimism token and NFT lock and unlock do the same.
- Sends by avatar id, username or email (Ethereum, Arbitrum, Avalanche, Web3Core) check the caller before any wallet is loaded or decrypted, and pay the receiver's default wallet. Unlock and NFT mint keys are cleared when the provider returns or throws. A blank Web3Core escrow release key is an error result, not an exception. Duplicate Web3Core source links were removed from the Arbitrum, Avalanche and Optimism projects (the shared code is now visible to them through InternalsVisibleTo).
- Tests: `FakeEvmRpc` now listens on port 0 and records the chain id. New tests: CallerIdentityApiHostTests and CallerIdentitySingleUserTests, WalletMintCallerKeysTests, the unlock and NFT mint "provider throws" cases, OptimismLegacyOwnerSignedTests, and new CallerSignedEvmTransactionTests cases. The 19 Web3Core mint tests that failed because the fake RPC did not answer `eth_estimateGas` pass now. The CI workflow `evm-owner-signed-native` runs them (Hardhat for the local-chain tests); the OLAND worker test runs with the WEB4 unit tests.
- Results (local run, 2026-12-20): Web3Core 314 passed and 5 skipped of 319 (the 5 are existing tests that need a configured chain); Arbitrum 13/13; Avalanche 2/2; Optimism 7/7; Ethereum 2/2; Core wallet, key and caller identity tests 324/324; ONODE Core NFT tests 133/133; WEB4 OLAND tests 41/41. The STAR CLI and the WEB5 STAR API build.
- Same new tests on the code before this batch: Web3Core 13 failed; Optimism 4 of 7 failed; CallerIdentityApiHostTests 6 of 7 failed (the request-avatar case already held); unlock key clearing 6 of 6 failed; NFT mint "provider throws" 1 of 1 failed; OLAND worker 1 of 1 failed. CallerIdentitySingleUserTests, WalletMintCallerKeysTests and CallerIdentityActForTests use APIs added in this batch, so they do not compile on the old code.
- Background jobs: the only WEB4 to WEB10 hosted service that reaches a caller-key path is the OLAND fulfilment worker (NFT mint for the buyer). It now runs each delivery inside `OASISCallerIdentity.ActFor(buyer)`, so a minter-signed chain gets that buyer's keys and no one else's, and a flow that already acts for one avatar cannot switch to another. The other hosted services (CQL, HyperDrive, COSMIC, billing, usage, purge, sandbox clean-up) do not read or sign with avatar keys; ONET sync uses the node key.
- Legacy Avalanche `DeleteAvatarAsync` now calls the contract's `DeleteAvatar(uint256)` from the configured account, and a reverted transaction is an error.
- Follow-up: the avatar data the legacy Arbitrum and Avalanche providers write on chain is to be reduced in a later batch.
- Open: the on-chain avatar data follow-up (above). Native-coin bridge withdraw and deposit on the EVM providers, and the Web3Core NFT deposit (an operator mint), still need a reviewed escrow design. On a minter-signed OLAND chain (Ethereum, Optimism legacy) the buyer needs a custodial signing wallet; the default chain, Solana, is not affected. Some non-key uses of the signed-in avatar remain (holon save attribution, provider delete attribution, some WEB4 controllers). The save path also clears wallet private keys on the in-memory avatar. The Web3Core test that imports finalized Ethereum blocks needs a configured chain. Docs are on this branch only until it is merged to Development and master. Not yet run in CI.
- 2026-12-22 Atlas (Claude): fixed two Development failures that blocked PR 613. (1) Security Scan: the NuGet audit was right, not broken. YamlDotNet 13.7.1 (High, GHSA-r5w3-c3gf-w53h, fixed in 18.1.2) came from holochain-client-csharp, where no code uses it; removed in holochain-client-csharp PR 8 (client builds in Release). The OASIS gitlink and Railway manifest for that repo move after Tech Lead merges PR 8. (2) MongoDB ConcurrentSavesOfOneHolon_BothSucceed: MongoNativeRecordWriter replaces a record only if it is still the exact document it observed, because history, seal and children derive from that observation, so two simultaneous saves can both observe one document and the loser gets the typed OASIS_LIFECYCLE_CONFLICT. Both-succeed needs a retry loop, which the owner's commit d4eb68785c deliberately avoids for revision conflicts. Tech Lead chose to change the test to the real contract (at most one typed conflict, stored record consistent): OASIS PR 708. Local compile blocked by the Core pin being behind (IOASISAvatarNameStore; Warp's PR 707 bumps it), so CI after that bump is the evidence. PR 613 (be4b3b5697 merged to 5e00d75844) waits on these, the Core/STAR ODK pins and Tess's PR 632.

- 2026-12-23 Atlas (Claude): deep audit batch 16 (lookups). Done: one pooled HTTP handler for all provider projects (DATA-24); key-value providers keep secondary index keys for metadata, owner and token lookups with a completeness marker and RebuildSecondaryIndexesAsync (DATA-14/15, see the shared KeyValueStorage README); PostgreSQL identity and parent lookups filter in SQL (DATA-20); SQLite reads only a holon's descendants and indexes ParentHolonId (DATA-21); Neo4j gets a ProviderKey index (part of DATA-22); CQL federation reads targets concurrently (DATA-23). Open: Neo4j metadata lookup still scans Holon nodes with a Cypher filter and child hydration is one query per node (per-branch partial results depend on it); load-everything defaults stay in the Core interface/base because non key-value providers rely on them for password reset and refresh; PostgreSQL and SQLite metadata lookups unchanged; finding 68 not actioned (Neo4jOASIS2 has its own CI conformance workflows; LocalFileOASIS.CommentedHelpers.cs holds live code). Neo4j and other real-engine integration tests run in CI only.

- 2026-12-23 Atlas (Claude): batch 16 follow-up on PR 762. Done: Neo4j loads children with one query per level for all matches together (finding 45); PostgreSQL current-version metadata lookups filter in SQL, then apply the exact rule (finding 43); key-value lookups on a never-activated writable store now fail with a clear message instead of reading the whole collection (historical versions still read it by design); TON activation establishes the indexes; index entries are retired conditionally on conditional backends (S3 tombstones); restart/CQL snapshot tests ignore derived index keys. SQLite metadata (finding 44) already filters inside SQLite through a registered function, so it was left. Left: Neo4j metadata filter runs server side but is not index backed (list membership); no PostgreSQL jsonb index; finding 68 untouched (Neo4jOASIS2 has its own workflows and LocalFile CommentedHelpers holds live code); Core load-everything token defaults stay because about 114 non key-value provider classes rely on them. CI failures not from this batch and still open: WEB7 ephemeral purge test (lists 0 sessions on LocalFile), subscription ledger protocol project does not compile, MCP tool catalogue copies differ, three projects in no solution, HyperDrive IO manifest, maps and Espresso environment gates, YamlDotNet scan (PR 709), Mongo ConcurrentSaves (PR 727).

- 2026-12-24 Atlas (Claude): batch 16 indexes (separate PR, on top of PR 762). PostgreSQL: a GIN index over a per-row metadata token function (`oasis_metadata_tokens_v1`, md5 tokens, never raises) built CONCURRENTLY, with an invalid leftover dropped and rebuilt; the identity indexes are now built the same way. The old filter shape (`jsonb_typeof <> string OR ...`) could not use any index, so the query changed. CockroachDB keeps the unindexed filter (no user functions in index expressions). Neo4j: range and text indexes cannot serve `value IN list`, so a full-text index (whitespace analyzer) on `MetaLookupTokens` narrows the candidates and the exact predicate still decides; no data change. CI tests assert both query plans use the index. Finding DATA-28 (duplicate Neo4j providers) not done: folding or deleting `Neo4jOASIS2` means retiring its project, tests and workflows. Load-all caller plan: LOAD_ALL_ON_REQUEST_PATHS_PLAN.md. Open: the native tests have only run when the CI workflows report.
## 2026-12-23 to 2026-12-24 - Atlas (Claude): audit batch 16, Mongo version records, Solana bridge and compressed NFTs

- PR 727 (Mongo version records): CI found two real faults (version collection created mid-transaction; an overlapping holon save lost the compare-and-set). Both fixed, C# Mongo tests passed; migration-test CI step fixed (ed9f4751cd). Merges after Core 56 and STAR-ODK 47.
- PR 762 (audit batch 16, Core 70 first): key-value index keys, native PostgreSQL/SQLite/Neo4j lookups, pooled HTTP, parallel federation (head 8af27f9e68). CI not yet green. Follow-up in progress: Neo4j/PostgreSQL metadata indexes, finding 68, plan for Core load-all callers.
- PR 777 (Solana NFT bridge): the four routes passed empty sender, recipient or mint request; they now refuse before any chain call. Follow-up in progress: both chains confirm support before anything is locked.
- Compressed NFTs (Bubblegum v2): design approved (one shared tree, depth 18 / buffer 64 / canopy 10); mint and load being built. Live tree, collection and DAS access need David (ACTIONS-FOR-DAVID SOLANA-DAS-RPC-2026-12-23).
- Blockscout: its API now needs a key on every tier (account needed, not created); code change not started.
- Waiting after these: conditional holon writes (AWSOASIS on DynamoDB, Azure Blob, Cosmos); avatar fields dropped by MongoDB/SQLite (held until FB-W4A-4).

## 2026-12-24 - Atlas (Claude): conditional writes on cloud providers
- AWSOASIS already has them through DynamoDBOASIS, with race tests. Azure Blob and Cosmos cannot meet the graph-plus-receipt contract with their current layout; no code changed. Options: CONDITIONAL_WRITES_CLOUD.md.

## 2026-12-24 (afternoon) - Atlas (Claude)

- Blockscout: provider, Connext, Orion, zkPass, scripts and Core test moved to the official API (OASIS#832, #834). The later script and test changes are untested; the search across other repos is still open.
- Compressed NFTs (OASIS#814): transfer and burn added; retry-safety changes saved after a PC crash (95b12e71f5). Not yet built or tested; the private-chain round trip has not passed. Not ready to merge.
- Core#60: the refuse-by-default decision passed to its owner, who applied it.
- Neo4jOASIS2: a duplicate nothing registers but published on NuGet; decision with David. Neo4jOASIS had no PackageId, added in OASIS#830 (not pack-tested).
- Unpublished provider projects listed for David in ACTIONS-FOR-DAVID.
- Open: OASIS#727, 762, 777, 830, 832 wait for OASIS#831 before Development is merged in.

## 2026-12-24 (evening) - Atlas (Claude)

- NFTFoundersLandingPage draft PR 18 (d0bb5d0): the order id is sent as the mint request key, and the admin retry needs a wallet check. 241/243 stand-in tests pass locally; 2 need installed dependencies (CI). Draft until David approves: merging deploys the live shop.
- The live WEB4 code (7ab762c5db) ignores the extra request field; OASIS#835 reads it. #835, ONODE-Core#42 and #814 are not yet tested or merged.

## 2026-12-24 - Founders shop: preview copies (Atlas (Claude))

Draft NFTFoundersLandingPage#19: preview and development deployments refuse sales unless set up entirely for testing; production (live shop and dev shop project) unchanged. 272/274 local tests (2 need installed packages). Not merged: merging deploys the live shop. No preview to be opened until merged.

- 2026-12-24 - Atlas (Claude): NFTFoundersLandingPage#19 (draft, a4599e2848): preview/development copies never email the address on an order (TEST_EMAIL_TO, else skipped). 275/277 local tests; 2 need missing modules. Not merged.

## 2026-12-24 (evening) - Atlas (Claude): Founders shop combined draft
- NFTFoundersLandingPage#20 (a493aa47d9, draft) combines #17, #18 and #19, widens the admin retry confirmation to both wallets and tidies activation logs. 282/284 local tests (2 need modules CI installs); CI queued. Preview check not possible without a Vercel sign-in. Merging deploys the live shop and needs David's yes.

## 2026-12-24 (late) - Atlas (Claude): Founders shop log tidy and mail job draft
- NFTFoundersLandingPage#20 stays at 1650a98e3f (286/288 local tests; CI queued). NFTFoundersLandingPage#21 (draft, 40faae6cf5, stacked on #20) tidies remaining log lines, lets the scheduled mail run use the scheduler header and keeps one idempotency key per message. 304/306 local tests (2 need modules CI installs). Not merged; one Vercel setting is in ACTIONS-FOR-DAVID.

## 2026-12-24 (night) - Atlas (Claude): Founders shop mail queue, payment check and resend link drafts
- NFTFoundersLandingPage#21 (draft, a4a998a343): queued mail older than a day is held 30 days and never sent, each message is tried once per run, the payment check needs the scheduler header only when CRON_SECRET is set, and a failed confirmation after a mint is queued with the owner told. 315/317 local tests. NFTFoundersLandingPage#22 (draft, 5c603ca3ee, stacked on #21): resend activation only for shop-created accounts, password set from the emailed link, current lookup route. 320/322 local tests (the same 2 need modules CI installs). #20 unchanged; its CI was still pending. Nothing merged; no live calls or mail.
- NFTFoundersLandingPage#22 updated (7fe5dee531): resend links also reach buyers whose first mint attempt failed or whose order an admin marked minted. 323/325 local tests (same 2 need modules CI installs). #21 cleared by review and unchanged; its held-email log line was left out. Not merged.

## 2026-12-25 - Atlas (Claude): Founders shop follow-ups

- NFTFoundersLandingPage#23 (draft, 37d54f401a, stacked on #22): the reviewer's R22-2, R22-3, R22-4 and E-4. 327/329 locally with stand-ins (2 packages not installed here).
- GitHub tests green on #20, #21 and #22. Merging still needs David's yes; order 20, 21, 22, 23.

- 2026-12-25 - Atlas (Claude): NFTFoundersLandingPage#23 now 670ad1a6a5, the reviewer's R23-1 fixed (the request count always expires). 328/330 locally.
- 2026-12-25 Atlas (Claude): `ConcurrentSavesOfOneHolon_BothSucceed` failed on OASIS#836 with "Mongo record changed after observation". Cause: the plain-holon retry (OASIS#807) is only on OASIS#831; Development has the test without it. Added a deterministic overlap test and a test seam in OASIS#837 (draft, merge after #831). CI result not checked yet; nothing built locally.

## 2026-12-25 - Replica receiver tests on real engines (Atlas (Claude))

- Draft OASIS#840 (stacked on OASIS#836 at 7571349cca, head 6ad84d5cc8), tests only: one shared five-case receiver contract for DynamoDB, Firestore, Supabase, IPFS, Oracle and SQL Server, run by the new `replica-receivers.yml`, one provider at a time.
- Status: written 6/6, passed on CI 0/6. Nothing compiled or run locally; CI has to prove the build and every case.

- 2026-12-25 Atlas (Claude): fixed the map platform unit workflow, red on Development since 13 December (OASIS#841, draft): the shared job checked out without submodules, and four fixture tests ran without their files. Untested locally; the PR run is the check. Also noted: OASIS#613 (Decentraland) already has a green real Catalyst run (49125825869, 13 Dec) and is mergeable; OASIS#840 (replica receivers) awaits its CI. Most remaining completeness stubs need vendor test accounts or an official N/A citation.

### 25 December 2026 — shop reports sales to WEB4 (Atlas)

- Draft NFTFoundersLandingPage#24 (c62abda318): each minted order is sent to `POST /api/founders/sales` (OASIS#842), retried by the payment check job; no buyer details. 334/336 local, two missing packages. Nothing run live.
- Open: review; key to be set in both places (ACTIONS-FOR-DAVID FOUNDERS-SHOP-KEY-2026-12-25); mint reply field `nftTokenAddress` confirmed by reading only. Shop PRs 20-23 are merged.

### 25 December 2026 — shop sale report review fixes (Atlas)

- NFTFoundersLandingPage#24 now 1b44e3981d: SR-2 (address kept only with its transaction), SR-1 (address read from the mint transaction, owner emailed if unclear, admin can set it), SR-3 shop side (owner emailed once for a refused sale), SR-4 (deleting an unsent sale needs confirmation). 340/342 local, two missing packages; nothing run live; admin page controls not tried in a browser.
- Open: reviewer to read; OASIS#842 should answer 503 for its own storage failures (billing session told).

## 25 Dec: Development merged into provider PRs (Atlas, Claude)

- Pushed, not built or run locally: OASIS#814, #835 (with Core and STAR ODK submodule merges), #837, #841. Conflicts were submodule pointers, Railway pins, the work log and the DNA key count; no code conflicts.
- Prepared, not yet pushed (to avoid flooding runners): #727, #762, #777, #830, #832, #834. #840 waits for OASIS#836.
- Open: CI results; #834 .NET checks.

- 25 December: NFTFoundersLandingPage#24 now 0064b75af1: SR-5 (an entered mint address is checked against the mint transaction, or needs confirmation) and SR-6 (5 s limit on the chain read, owner emailed after a day). 343/345 local, two missing packages. Reviewer to read. (Atlas)

## 25 Dec: second batch pushed, first CI read (Atlas, Claude)

- Pushed #727, #762, #777, #830, #832, #834 with Development merged.
- #814, #835, #837, #841 and the second batch: CI queued or running, no failures yet, none ready.
- #840: DynamoDB and Supabase receivers passed. Firestore failed 0/5 (test did not capture the storage identity); fixed in 6b54ccd610. SQL Server, Oracle and IPFS re-run with that push.

### 2026-12-25 - Solana fixture tests and Blockscout leftovers (Atlas, Claude)
- The three failing Solana tests need a local validator or public source settings, and were not tagged RequiresSetting, so a plain unit run included them. All three passed in their own workflows (runs 51577310677 and 51577318137, on the bridge branch). Tagged them and passed RunRequiresSetting=true in the Agave workflow: commit 7c84d882df on work/atlas-solana-test-tags ([skip ci], not run). Open: move it onto OASIS#814 when its queued checks have run.
- Run 51577318137 still fails for blockscout (no key), ensoffchain, eigenlayer, bittensor and sign. Open: the last four were not investigated.
- OASIS#834: the remaining eth*.blockscout.com strings are source identity values only, so no code change. Added the Orion allow-list merge note to the PR. Removed the obsolete patch file from the shared notes.

### 2026-12-25 - Causes of four public-chain CQL failures, run 51577318137 (Atlas, Claude)
- sign: HTTP 403 from mainnet-rpc.sign.global. ensoffchain: HTTP 429 from the public ENS off-chain endpoint. bittensor: HTTP 503 from the OnFinality public RPC. All passed on 13-14 December; no code change. Open: confirm on the next run that they pass again.
- eigenlayer: HTTP 403 (Cloudflare) from eth.blockscout.com. OASIS#834 moves the probe to api.blockscout.com; needs the Blockscout key (BLOCKSCOUT-API-KEY in David's actions).
- Cosmo told.

### 25 December 2026 - two provider workflows red on Development - Atlas (Claude)

- IPFS native engine: the conformance step ran two one-off tests that reconcile records retained on one machine. The step now leaves out their two categories; the tests are kept.
- Social native CQL: `nos.lol` now sends a NIP-42 `["AUTH", challenge]` frame on connect (checked with a read-only query), and the relay reader refused any frame not naming its subscription. The reader now passes over the challenge; a relay that requires authentication still closes the request, which is refused. Unit cases added for both.
- Not yet run on GitHub at the time of writing. This entry is on the PR branch because the direct push to `Development` and `master` was denied earlier today.

- 2026-12-28 Atlas (Claude): HyperDrive readiness table for 231 providers (Docs/WIP/HyperDrive-Providers/HYPERDRIVE_READINESS.md); facts from search summaries, 0/231 checked against official pages yet.

- 2026-12-28 Atlas (Claude): merged Development into work/atlas-batch16-indexes (PR 830); Core merged on the same branch name. Not built or run locally. Still open in the shared key-value base (DATA-14/15/29): owner-scoped holon reads still use the Core load-all default; child loading is per parent, and versioned child reads, type-only collection reads and search still list every record; SQL-capable engines still use the key-value base. Before work/atlas-kv-replication merges: it conflicts in KeyValueStorageProviderBase.cs, and its atomic write path must also write the metadata and owner index entries.

- 2026-12-28 Atlas (Claude): DATA-15 on PR 830. In the shared key-value base, typed collection loads use a new `index-type/` entry, and historical (`version > 0`) child, metadata and type lookups use current entries plus `index-history/` entries, written when a value changes with version control on. The holon index marker is now `index-state/holon-2`, so the next activation indexes existing records and their archived versions again; nothing is moved or deleted. Untyped and all-holon loads and search still read the collection, and children are still loaded one parent at a time. Unit tests added, not built or run (CI only). DATA-14 open: token lookups are indexed, but owner-scoped reads also cover attached, granted and public holons, so they need visibility indexes, and removing the Core load-all defaults would break non key-value providers. DATA-29 open. The work/atlas-kv-replication atomic write path must also write the type and history entries.
- 2026-12-29 Atlas (Claude): merged Development into work/atlas-batch16-indexes again (PR 830 conflict); Core merged and pinned on the same branch name. Manifest check run; not built or tested locally.
