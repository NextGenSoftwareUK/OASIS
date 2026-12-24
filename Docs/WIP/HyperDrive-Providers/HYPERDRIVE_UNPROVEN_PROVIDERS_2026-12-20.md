# HyperDrive: providers with no row in the feature matrix (20 December 2026)

Warp (Claude). Source: providers marked no in the HyperDrive column of `Docs/MASTER_ROADMAP.md` that have no row in `HYPERDRIVE_FEATURE_MATRIX.md` (137 providers report, 408/411 cells). This is a first sort by source evidence, not a ruling. "Source has SaveHolon" means a non-test .cs file in the provider calls or defines SaveHolon; it does not prove the provider stores holons. Each row needs either a peer test in CI or an exclusion with an official-documentation or code citation.

| Provider | Category | Source has SaveHolon | Next action |
|---|---|---|---|
| ActivityPubOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| AlchemyOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| AlgoliaOASIS | Storage | yes (1 files) | hosted-only: needs a test account, tracked in `ACTIONS-FOR-DAVID.md` (Algolia, Cloudinary, Databricks, Redshift, Snowflake, Xata, MotherDuck, Oracle Object Storage); prove in CI once the account exists |
| AxelarOASIS | Blockchain | no | exclude if non-storage (cite code or docs); else implement storage first |
| BiconomyOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| CargoOASIS | Other | no | exclude if non-storage (cite code or docs); else implement storage first |
| ChainLinkOASIS | Blockchain | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| ChainflipOASIS | Blockchain | no | exclude if non-storage (cite code or docs); else implement storage first |
| ChainlinkFunctionsOASIS | Blockchain | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| CloudinaryOASIS | Storage | yes (1 files) | hosted-only: needs a test account, tracked in `ACTIONS-FOR-DAVID.md` (Algolia, Cloudinary, Databricks, Redshift, Snowflake, Xata, MotherDuck, Oracle Object Storage); prove in CI once the account exists |
| CovalentOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| DiscordOASIS | Social | yes (2 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| DuneAnalyticsOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| EASOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| ENSOffchainOASIS | Identity | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| EdgeSQLiteOASIS | Storage | no | exclude: already listed as not a storage provider in the roadmap (EdgeSQLite and HoloOASIS.Edge); add the code citation when the row is closed |
| EigenLayerOASIS | Blockchain | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| EspressoSystemsOASIS | Blockchain | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| GOMapOASIS | Maps | no | exclude if non-storage (cite code or docs); else implement storage first |
| GelatoNetworkOASIS | Blockchain | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| GitcoinPassportOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| GoogleMapsOASIS | Maps | no | exclude if non-storage (cite code or docs); else implement storage first |
| HEREMapsOASIS | Maps | no | exclude if non-storage (cite code or docs); else implement storage first |
| HyperlaneOASIS | Blockchain | no | exclude if non-storage (cite code or docs); else implement storage first |
| InfuraOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| IntelOpenVINOOASIS | Other | no | exclude if non-storage (cite code or docs); else implement storage first |
| LayerZeroOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| LayerZeroV2OASIS | Blockchain | no | exclude if non-storage (cite code or docs); else implement storage first |
| LensOASIS | Social | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| LensV2OASIS | Social | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| LitProtocolOASIS | Social | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| LivepeerOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| MapboxOASIS | Maps | no | exclude if non-storage (cite code or docs); else implement storage first |
| MoralisOASIS | Blockchain | yes (3 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| MoralisStreamsOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| MotherDuckOASIS | Storage | no | hosted-only: needs a test account, tracked in `ACTIONS-FOR-DAVID.md`; prove in CI once the account exists (SaveHolon is not in the provider source, so check how it stores before proving) |
| NansenOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| NianticLightshipOASIS | Maps | no | exclude if non-storage (cite code or docs); else implement storage first |
| OpenZeppelinDefenderOASIS | Blockchain | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| OracleObjectStorageOASIS | Cloud | no | hosted-only: needs a test account, tracked in `ACTIONS-FOR-DAVID.md`; prove in CI once the account exists (SaveHolon is not in the provider source, so check how it stores before proving) |
| OrionProtocolOASIS | Other | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| PimlicoOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| PinataOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| PolybaseOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| PolygonIDOASIS | Identity | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| PrivyOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| PrivyServerWalletsOASIS | Identity | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| ProofOfHumanityOASIS | Identity | no | exclude if non-storage (cite code or docs); else implement storage first |
| PushProtocolOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| QuickNodeOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| ReadyPlayerMeOASIS | Maps | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| ReclaimProtocolOASIS | Network | no | exclude if non-storage (cite code or docs); else implement storage first |
| ReservoirOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| SelfProtocolOASIS | Identity | no | exclude if non-storage (cite code or docs); else implement storage first |
| StargateOASIS | Blockchain | no | exclude if non-storage (cite code or docs); else implement storage first |
| StoryProtocolOASIS | Social | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| SuiZkLoginOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| SynapseOASIS | Blockchain | no | exclude if non-storage (cite code or docs); else implement storage first |
| TenderlyOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| TheGraphOASIS | Social | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| TheSandboxOASIS | Maps | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| WRLD3DOASIS | Maps | no | exclude if non-storage (cite code or docs); else implement storage first |
| WakuOASIS | Network | yes (2 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| WorldIDOASIS | Social | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| WormholeOASIS | Blockchain | no | exclude if non-storage (cite code or docs); else implement storage first |
| XMTPOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| ZapperOASIS | retired (no project folder) | n/a | exclude: retired provider, confirm in roadmap |
| ZeroDevOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| ZkSyncSSOOASIS | Network | yes (1 files) | prove: add peer test to a CI workflow, or exclude with citation if it cannot store |
| deBridgeOASIS | Blockchain | no | exclude if non-storage (cite code or docs); else implement storage first |
| zkPassOASIS | Identity | no | exclude if non-storage (cite code or docs); else implement storage first |

Totals: 47 to prove or exclude with citation, 23 with no SaveHolon in source, 1 retired. Next: take the Storage and Cloud rows first (Algolia, Cloudinary, MotherDuck, OracleObjectStorage, EdgeSQLite are hosted-only or already explained in CURRENT_STATUS.md).

## Network rows: findings so far (20 December 2026, Warp (Claude))

Read the SaveHolon override in each provider's source. Method: open the file, read the body; nothing was run.

| Provider | What SaveHolon does | Reading |
|---|---|---|
| AlchemyOASIS | returns an error: "Send signed transactions via eth_sendRawTransaction" (`AlchemyOASIS.cs`, SaveHolonAsync and SaveHolonsAsync) | write-refuser: exclude with that code as the reason |
| InfuraOASIS | delegates to an inner EVM provider when one is configured, else uploads the holon JSON to IPFS through Infura | prove through the EVM path (same peer test as the EVM providers), and check the IPFS path |
| CovalentOASIS, QuickNodeOASIS | delegate to an inner EVM provider (`_evm`) | prove through the EVM path or exclude if no EVM peer is configured |
| BiconomyOASIS, PimlicoOASIS | one-line overrides (expression-bodied); not yet read to the end | read the line to see whether it refuses or delegates |

Still to read: the other Network rows, then Social, Identity, Blockchain, Maps and Other.

Second pass (20 December 2026, Warp (Claude), source read, nothing run):

- ActivityPubOASIS: `SaveHolonAsync` returns `RejectPrivateRecordStorage`: write-refuser (see `ACTIVITYPUB_PROVIDER_IMPLEMENTATION_AUDIT.md`).
- BiconomyOASIS, PimlicoOASIS, EASOASIS, XMTPOASIS, ZeroDevOASIS: `SaveHolonAsync` is `_evm != null ? _evm.SaveHolonAsync(...) : NoRecordStore<IHolon>()`, so each stores through an inner EVM provider when one is configured and otherwise refuses. Prove them through the EVM peer path; without an EVM peer they are write-refusers.
- Still unread: DuneAnalytics, GitcoinPassport, LayerZero, Livepeer, MoralisStreams, Nansen, Pinata, Polybase, Privy, PushProtocol, ReclaimProtocol (no SaveHolon override), Reservoir, SuiZkLogin, Tenderly, Waku, ZkSyncSSO, then Social, Identity, Blockchain, Maps and Other. A quick one-line extraction picked up the wrong method for several, so read each file by hand.

Third pass, rest of the Network rows (20 December 2026, Warp (Claude), source read, nothing run):

- Write-refusers (SaveHolon returns an error, so nothing is stored): LayerZeroOASIS (needs an on-chain endpoint contract), PushProtocolOASIS (needs a channel key and the Push SDK), SuiZkLoginOASIS (needs a zkLogin-signed transaction), NansenOASIS, PolybaseOASIS and PrivyOASIS (one-line error returns). Exclude each with its code message as the reason.
- Store through EVM or refuse: ZkSyncSSOOASIS (same pattern as Biconomy and the others above).
- Real remote writes, so each needs a hosted account and is a candidate for a peer test or a documented hosted-only exclusion: DuneAnalyticsOASIS (creates a saved query), GitcoinPassportOASIS (triggers a re-score, not a holon store), LivepeerOASIS (creates streams or assets), MoralisStreamsOASIS (creates or updates a stream), ReservoirOASIS (token-keyed write), TenderlyOASIS (creates a simulation or object), WakuOASIS (publishes a message). None of these is a general holon store; the honest classification is "action API", to be excluded with a citation unless a round trip can be proved.
- Not read in full: PinataOASIS (no override found in the main file; check its partial files), ReclaimProtocolOASIS (no SaveHolon override).

Fourth pass, Social, Identity, Maps and Other (20 December 2026, Warp (Claude), source read, nothing run):

- Write-refusers (error from SaveHolon, message names the reason): LensV2OASIS (writes need a Lens auth token), ENSOffchainOASIS (read-only name resolver), TheSandboxOASIS (LAND ownership is on-chain; writes not supported). Exclude with the code message as the reason.
- Store through an inner EVM provider or refuse: LitProtocolOASIS, StoryProtocolOASIS, PolygonIDOASIS, OrionProtocolOASIS. Prove through the EVM peer path.
- Remote action APIs needing hosted accounts: DiscordOASIS, TheGraphOASIS, WorldIDOASIS, PrivyServerWalletsOASIS, ReadyPlayerMeOASIS (each does a real HTTP call in SaveHolon). Not general holon stores: exclude with a citation unless a round trip can be proved. LensOASIS delegates to its own async save (read that body next).
- No SaveHolon override at all (they inherit the base refusal): ProofOfHumanityOASIS, SelfProtocolOASIS, zkPassOASIS, GOMapOASIS, GoogleMapsOASIS, HEREMapsOASIS, MapboxOASIS, NianticLightshipOASIS, WRLD3DOASIS, CargoOASIS, IntelOpenVINOOASIS. Exclude as non-storage, citing that the provider has no write path in source.
- Still to do: the Blockchain rows, and then turn these findings into matrix exclusions or CI peer tests row by row.

Fifth pass, Blockchain rows (20 December 2026, Warp (Claude), source read, nothing run). This completes the first read of every row.

- Write-refuser: EspressoSystemsOASIS ("Espresso blockchain data is immutable").
- Store through an inner EVM provider or refuse (read-only without one): ChainlinkFunctionsOASIS, EigenLayerOASIS, GelatoNetworkOASIS. ChainLinkOASIS and OpenZeppelinDefenderOASIS delegate to an inner store or return NoRecordStore. Prove through the EVM peer path.
- Real remote call: MoralisOASIS (HTTP write, hosted account needed).
- No SaveHolon override (inherit the base refusal): AxelarOASIS, ChainflipOASIS, HyperlaneOASIS, LayerZeroV2OASIS, StargateOASIS, SynapseOASIS, WormholeOASIS, deBridgeOASIS. These are bridge and messaging providers: exclude as non-storage, citing that source has no write path.

Next step for the whole list: one CI peer test over the EVM-delegating providers (they share an inner EVM store, so a single parameterised test covers them), then the matrix exclusions for the write-refusers and no-override rows, each citing the source file and message above.

## Exclusions (20 December 2026, Warp (Claude); decision by the Tech Lead the same day)

A provider is excluded from the HyperDrive count only when its service is not a data store by nature. Each row cites the SaveHolon code (see the passes above) and a vendor page that was fetched and read. 14 providers, 42 cells.

| Provider | Vendor page | What it shows |
|---|---|---|
| AxelarOASIS | https://docs.axelar.dev/learn | Cosmos-based chain linking other chains for cross-chain messages and tokens |
| ChainflipOASIS | https://docs.chainflip.io/ | validator network for cross-chain swaps and liquidity |
| HyperlaneOASIS | https://docs.hyperlane.xyz/docs/intro | interoperability protocol passing messages and assets between chains |
| LayerZeroV2OASIS | https://docs.layerzero.network/v2 | omnichain messaging between chains |
| StargateOASIS | https://docs.layerzero.network/v2/concepts/applications/stargate-finance/ | cross-chain liquidity pool and bridge on LayerZero V2 |
| WormholeOASIS | https://wormhole.com/docs/ | cross-chain token and message transfer |
| deBridgeOASIS | https://docs.debridge.com/ | non-custodial cross-chain swaps and contract calls |
| GoogleMapsOASIS | https://developers.google.com/maps/documentation | mapping, routing and places APIs |
| HEREMapsOASIS | https://docs.here.com/ | mapping, location data and navigation APIs |
| MapboxOASIS | https://docs.mapbox.com/ | map, navigation and search SDKs |
| ENSOffchainOASIS | https://docs.ens.domains/resolvers/ccip-read | name resolution that reads from an offchain gateway; our code says read-only resolver |
| EspressoSystemsOASIS | https://docs.espressosys.com/network/ | settlement and finality network for other chains; our code says the data is immutable |
| SelfProtocolOASIS | https://docs.self.xyz/ | identity proof service, returns proofs of attributes |
| IntelOpenVINOOASIS | https://docs.openvino.ai/ | toolkit to run AI model inference |

Not excluded yet, kept counted as unproven (no confirming vendor page, or the page does not settle it): SynapseOASIS (docs host ownership unclear), LayerZeroOASIS (v1; the page read was v2), NianticLightshipOASIS, WRLD3DOASIS (domain lost), GOMapOASIS, ProofOfHumanityOASIS, zkPassOASIS, CargoOASIS, TheSandboxOASIS, PushProtocolOASIS. Providers whose service could store but our write path is missing or refuses were sent to Atlas as real-method gaps.

## Correction (20 December 2026, Warp (Claude)): 16 of these were already proven

The EVM-delegating providers are in the `evm-native-storage` workflow (list in `Scripts/TestHosts/run-local-evm-storage-conformance.cjs`), which runs HyperDrive feature conformance against an in-process Hardhat chain and prints one HYPERDRIVE_MATRIX line each. Run 49349569759 (Development, commit f4d236bf06, 14 Dec 2026, success) shows replication, load balancing and failover all pass for: Biconomy, ChainLink, ChainlinkFunctions, EAS, EigenLayer, GelatoNetwork, Infura, LitProtocol, OrionProtocol, Pimlico, PolygonID, QuickNode, StoryProtocol, XMTP, ZeroDev and ZkSyncSSO. They were only missing from the generated matrix, which is now merged (456 of 459 cells, 153 providers). The "peer test over the EVM providers" next step above is therefore already done; strike those 16 rows from the unproven list. Counts: 71 no-row providers, less these 16 and the 14 exclusions, leaves 41 unproven. Total base is 153 reporting plus 41 = 194 providers, 582 cells, so track 5 reads 456/582 (the earlier 408/447 in this file's Exclusions section and in the 20 Dec roadmap note used the old 163-provider base and is superseded). Covalent and OpenZeppelinDefender are not in that runner and stay unproven.

Second correction (20 December 2026, Warp (Claude)): the first Network table above said CovalentOASIS delegates SaveHolon to an inner EVM provider. That was wrong. `CovalentOASIS.cs` (SaveHolonAsync, SaveHolonsAsync) returns an error saying it is a read-only analytics API; it has no ConfigureEvm and is not in the EVM runner. OpenZeppelinDefenderOASIS returns NoRecordStore from SaveHolonAsync (an automation and admin service). Both are write-refusers: candidates for exclusion once a fetched vendor page shows the service is not a data store; until then they stay counted as unproven.

## Exclusions, round 2 (20 December 2026, Warp (Claude))

Four more providers excluded as non-data-stores, each with its SaveHolon code (see the passes above) and a fetched vendor page. Total excluded: 18 (54 cells).

| Provider | Vendor page | What it shows |
|---|---|---|
| CovalentOASIS | https://goldrush.dev/docs/ | read-only API of indexed onchain balances, transactions and prices (GoldRush is Covalent's current product name; the page does not say "Covalent"); our code says read-only analytics API |
| ProofOfHumanityOASIS | https://docs.kleros.io/products/proof-of-humanity | registry that verifies each person is a unique human |
| PushProtocolOASIS | https://comms.push.org/docs/notifications | decentralized network that sends notifications to wallet addresses |
| NianticLightshipOASIS | https://nianticspatial.com/docs/nsdk/features/lightship_vps/ | Lightship VPS is a positioning service against Niantic's map |

Still counted as unproven (no page that settles it): OpenZeppelinDefenderOASIS (no docs page found), CargoOASIS (no vendor found), zkPassOASIS (no definition page), WRLD3DOASIS (product appears defunct), TheSandboxOASIS (page does not say LAND is not a data store), SynapseOASIS (official host redirects to a host I cannot tie to the vendor; may now be part of Cortex), GOMapOASIS (only a Unity Asset Store listing, not a docs site). Note: PushProtocolOASIS was on the list sent to Atlas as a real-method gap; it is withdrawn from that list.

Counts: 208 providers less 18 exclusions = 190 providers, 570 cells; proven 456. Track 5 reads 456/570.

## Exclusions, round 3 (21 December 2026, Warp (Claude), with Atlas (Claude))

- zkPassOASIS excluded: its FAQ (https://docs.zkpass.org/supports/faq, fetched; the old gitbook address redirects there) says TransGate runs client side and does not keep the user's private data, and the verifier cannot access it. It is a proof protocol, not a data store. Total excluded: 19 (57 cells).
- OpenZeppelinDefenderOASIS is retired (Atlas, PR 627, Defender sunset), so it leaves the provider total (208 to 207). It is not an exclusion.
- SynapseOASIS stays counted: Atlas cites a bridge page, but the docs host redirects to a host I cannot tie to the vendor, so I could not confirm the page myself. WRLD3D, Cargo, TheSandbox and GOMap stay counted; Atlas is looking for vendor pages.
- Counts: 207 providers less 19 exclusions = 188 providers, 564 cells; proven 456. Track 5 reads 456/564.

## Exclusions, round 4 (21 December 2026, Warp (Claude), with Atlas (Claude))

Two map renderers excluded. Total excluded: 21 (63 cells).

| Provider | Vendor page (fetched) | What it shows |
|---|---|---|
| WRLD3DOASIS | https://github.com/wrld3d/wrld.js | JavaScript library that embeds 3D maps in web pages on Leaflet; a display library, not a data store. The old wrld3d.com site is not confirmed live, so the provider is excluded as a renderer, not retired. |
| GOMapOASIS | https://assetstore.unity.com/packages/tools/integration/go-map-3d-map-for-ar-gaming-68889 | the vendor's Unity Asset Store package for AR map rendering; a store listing, not a docs site. |

Still counted: SynapseOASIS (docs host redirects to a host not tied to the vendor), CargoOASIS (no vendor-owned page), TheSandboxOASIS (waiting on David's developer-API access). Counts: 207 providers less 21 exclusions = 186 providers, 558 cells; proven 456. Track 5 reads 456/558.
