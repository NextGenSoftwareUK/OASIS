# Native CQL: the 69 providers not yet CI-verified (2026-12-07, Cosmo (Claude))

171/240 are verified (NATIVE_CQL_VERIFIED.txt). A provider moves to that list only when its CI job is green.

## Written, waiting for CI (27)

AWSS3, MinIO, Upstash, VercelKV, CloudflareD1, Cloudflare, Ceramic, Appwrite, Tableland, Urbit, Fastly, ONION-Protocol, Nostr, Arweave (its gateway has returned 500 to GitHub runners), Ankr, QuickNode, Infura, Web3Core, Biconomy, Goldsky, Pimlico, Farcaster, Zcash, Decentraland, HoloOASIS.Desktop, HoloOASIS.Unity, Temporal.

## Needs an account or key from David (24)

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
| TRON | TronGrid API key |
| Xata | database URL and key |
| ZeroDev | project id |
| Zilliz | Zilliz Cloud cluster (its query source only accepts that host) |

Most of these still need CQL written (Algolia, BigQuery, Databricks, MotherDuck, Redshift, Snowflake, Telegram, TRON, OracleObjectStorage and Zilliz already have it).

## Retired or unreachable (14)

None of these has an official shutdown source recorded here yet, so none is proved impossible. Atlas owns retirement; Galadriel and Zapper are already being retired.

Galadriel, Zapper, Fauna, Polybase, Reservoir, OpenZeppelinDefender, Loom, Basechain, Cargo, ProviderName (a template, not a provider), ReadyPlayerMe, GelatoNetwork, OrionProtocol, PLAN. Observed on 2026-12-07: the API hosts of ReadyPlayerMe, GelatoNetwork and PLAN did not answer.

## No query surface as built, or no data (4)

| Provider | Why |
|---|---|
| XMTP | holon save and load are not implemented in the provider; it needs a storage design first |
| EdgeSQLite | a HyperDrive sync state store, not a storage provider |
| HoloOASIS.Edge | a replication target, not a storage provider |
| Synapse | CQL is written; its test needs three real RFQ transaction ids |
