# Native CQL: the 34 providers not yet CI-verified (2026-12-07, Cosmo (Claude))

201/233 are verified (240 listed, less 2 that are not storage providers and 5 confirmed retired) (NATIVE_CQL_VERIFIED.txt). A provider moves to that list only when its CI job is green.

## Written, not yet green (12)

Also written, with the account or key listed below: Algolia, BigQuery, Databricks, MotherDuck, Redshift, Snowflake, Telegram, OracleObjectStorage, Zilliz and Upstash (`upstash-native-cql.yml`).

| Provider | State |
|---|---|
| Xata | now over the branch's PostgreSQL connection (the Xata Lite REST data API was [retired on 28 February 2026](https://github.com/xataio/client-ts)); `xata-native-storage.yml` runs on Xata's own PostgreSQL image, so it needs no key |
| ZeroDev | CQL over `ConfigureEvm` storage, verified by the local EVM chain in `evm-native-storage.yml`, so it needs no project id |

## Needs an account or key from David (10)

| Provider | What is needed |
|---|---|
| Algolia | application id and API key |
| BigQuery | Google Cloud project (the emulator rejects MERGE) |
| Databricks, MotherDuck, Redshift, Snowflake | a workspace or database and credentials for each |
| OracleObjectStorage | Oracle Cloud bucket and keys |
| Telegram | bot token and test chat |
| Upstash | REST URL and token of an empty database |
| Zilliz | Zilliz Cloud cluster (its query source only accepts that host) |

The CQL already written for these is listed under "Written, not yet green".

## No holon query surface as built (12, still counted; no key needed)

Checked against the vendor documentation on 2026-12-28. No CQL was written, because there are no stored holons to query.

| Provider | Why | Source |
|---|---|---|
| Covalent | read-only chain data; every Foundational API endpoint is a GET and saving a holon is refused | [GoldRush docs index](https://goldrush.dev/docs/llms.txt) |
| Nansen | read-only wallet analytics; no endpoint stores customer records | [Nansen API overview](https://docs.nansen.ai/api/overview.md) |
| DuneAnalytics | holons map to saved Dune queries and executions, which keep no OASIS id. Dune can query [uploaded tables](https://dune.com/docs/api-reference/tables/endpoint/overview), but the provider stores no holons in them; adding that would be a new storage design | [Dune uploads](https://docs.dune.com/api-reference/tables/endpoint/uploads-create) |
| Moralis | holons are posted to an IPFS path with a contract-read fallback; Moralis documents no IPFS list or resolve endpoint, and its contract function call is a deprecated single-key read | [Moralis docs index](https://docs.moralis.com/llms.txt), [run contract function](https://docs.moralis.io/web3-data-api/evm/reference/run-contract-function) |
| MoralisStreams | holons map to webhook stream settings, which keep no OASIS id; listing filters only by status | [get streams](https://docs.moralis.com/streams/api-reference/streams/get-streams.md) |
| Privy | the provider has no record store for holons | [user search](https://docs.privy.io/api-reference/users/search) (no custom metadata filter) |
| PrivyServerWallets | holons map to wallets, which store no holon data; wallet listing filters only by fixed wallet fields | [list wallets](https://docs.privy.io/api-reference/wallets/get-all) |
| GoogleMaps | map renderer (`IOASISMapProvider`), stores no holons | [Maps Platform docs](https://developers.google.com/maps/documentation) |
| HEREMaps | map renderer, stores no holons | [HERE docs](https://docs.here.com/) |
| Mapbox | map renderer, stores no holons; its Datasets API cannot filter features by property | [Datasets API](https://docs.mapbox.com/api/maps/datasets/) |
| NianticLightship | map renderer, stores no holons; the SDK is for Unity, Swift and Kotlin clients | [Niantic Spatial docs](https://www.nianticspatial.com/docs) |
| WRLD3D | map renderer, stores no holons; wrld3d.com now serves unrelated gambling content | [wrld.js](https://github.com/wrld3d/wrld.js) |

## Retired (5, out of the total, confirmed by Atlas on 2026-12-08)

ReadyPlayerMe (shut down 31 Jan 2026 after Netflix bought it), Zapper (all services stopped 3 Aug 2026, per Zerion's migration guide), Reservoir (NFT API shut down 15 Oct 2025), OpenZeppelinDefender (retired by decision on PR 561, approved by David), ProviderName (a template, not a provider). Sources are in Atlas's work log and ACTIONS-FOR-DAVID.

## Unreachable or unresolved, still counted (8)

| Provider | State |
|---|---|
| Fauna | Atlas believes it shut down in 2025; no citation saved yet |
| Polybase | testnet unreachable; no official notice; David has not confirmed |
| Galadriel | devnet gave no answer; not a shutdown notice |
| GelatoNetwork | relay host has no DNS answer, but the network is live; keep |
| Loom | this is loom.com video, not Loom Network, so it is alive; needs its own account |
| OrionProtocol | endpoint unresolved; David must identify one or approve a correction |
| PLAN | plan-core deleted and hosts do not resolve; retirement waits on David (PLANOASIS-RETIRE-OR-REWRITE-2026-12-05) |
| Cargo | no record of it |

## Not storage providers (2)

| Provider | Why |
|---|---|
| EdgeSQLite | a HyperDrive sync state store, not a storage provider |
| HoloOASIS.Edge | a replication target, not a storage provider |
