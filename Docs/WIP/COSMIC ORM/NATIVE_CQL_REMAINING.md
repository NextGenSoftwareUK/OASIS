# Native CQL: the 34 providers not yet CI-verified (2026-12-07, Cosmo (Claude))

201/233 are verified (240 listed, less 2 that are not storage providers and 5 confirmed retired) (NATIVE_CQL_VERIFIED.txt). A provider moves to that list only when its CI job is green.

## Written, not yet green (11)

Also written, with the account or key listed below: Algolia, BigQuery, Databricks, MotherDuck, Redshift, Snowflake, Telegram, OracleObjectStorage, Zilliz and Upstash (`upstash-native-cql.yml`).

| Provider | State |
|---|---|
| Xata | now over the branch's PostgreSQL connection (the Xata Lite REST data API was [retired on 28 February 2026](https://github.com/xataio/client-ts)); `xata-native-storage.yml` runs on Xata's own PostgreSQL image, so it needs no key |

## Needs an account or key from David (23)

| Provider | What is needed |
|---|---|
| Algolia | application id and API key |
| BigQuery | Google Cloud project (the emulator rejects MERGE) |
| Covalent, DuneAnalytics, Nansen | API key for each |
| Databricks, MotherDuck, Redshift, Snowflake | a workspace or database and credentials for each |
| GoogleMaps, HEREMaps, Mapbox, NianticLightship, WRLD3D | API key for each |
| Moralis, MoralisStreams | Moralis API key |
| OracleObjectStorage | Oracle Cloud bucket and keys |
| Privy, PrivyServerWallets | Privy app id and secret |
| Telegram | bot token and test chat |
| Upstash | REST URL and token of an empty database |
| ZeroDev | project id |
| Zilliz | Zilliz Cloud cluster (its query source only accepts that host) |

The CQL already written for these is listed under "Written, not yet green".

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

## No query surface as built, or no data (2, not storage providers)

| Provider | Why |
|---|---|
| EdgeSQLite | a HyperDrive sync state store, not a storage provider |
| HoloOASIS.Edge | a replication target, not a storage provider |
