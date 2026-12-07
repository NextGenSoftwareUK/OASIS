# Native CQL: the 63 providers not yet CI-verified (2026-12-07, Cosmo (Claude))

177/240 are verified (NATIVE_CQL_VERIFIED.txt). A provider moves to that list only when its CI job is green.

## Written, waiting for CI (23)

AWSS3, MinIO, Upstash, VercelKV, CloudflareD1, Ceramic, Appwrite, Tableland, Urbit, Fastly, ONION-Protocol, Nostr, Arweave (its gateway has returned 500 to GitHub runners), Ankr, QuickNode, Infura, Web3Core, Zcash, HoloOASIS.Desktop, HoloOASIS.Unity, Temporal, Basechain, TRON (now read through the keyless PublicNode SolidityNode; passes locally).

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
| Xata | database URL and key |
| ZeroDev | project id |
| Zilliz | Zilliz Cloud cluster (its query source only accepts that host) |

Most of these still need CQL written (Algolia, BigQuery, Databricks, MotherDuck, Redshift, Snowflake, Telegram, OracleObjectStorage and Zilliz already have it).

## Retired or unreachable (13)

None of these has an official shutdown source recorded here yet, so none is proved impossible. Atlas owns retirement; Galadriel and Zapper are already being retired.

Galadriel, Zapper, Fauna, Polybase, Reservoir, OpenZeppelinDefender, Loom, Cargo, ProviderName (a template, not a provider), ReadyPlayerMe, GelatoNetwork, OrionProtocol, PLAN. Observed on 2026-12-07: the API hosts of ReadyPlayerMe, GelatoNetwork and PLAN did not answer.

## No query surface as built, or no data (4: Synapse and XMTP are workable; the other two are not storage providers)

| Provider | Why |
|---|---|
| XMTP | holon save and load are not implemented in the provider; it needs a storage design first |
| EdgeSQLite | a HyperDrive sync state store, not a storage provider |
| HoloOASIS.Edge | a replication target, not a storage provider |
| Synapse | CQL is written; its test needs three real RFQ transaction ids |
