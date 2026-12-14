# Native data import (holonizing existing provider data)

`IOASISStorageProvider.Import`/`Export` move **OASIS holons** in and out of a provider. Native data import is the other
half: it reads data that **other applications** already wrote into a provider's own store (a Mongo collection, a SQL
table, a wallet's accounts, a SOLID pod) and turns it into holons. After that the data is ordinary OASIS data: CQL queries
it, HyperDrive replicates it and fails over for it.

The [Track 4 provider inventory](../WIP/COSMIC%20ORM/GPT_TRACK4_IMPORT_VIRTUAL_MAPPING_LEDGER.md#provider-inventory) lists the native import and general virtual mapping evidence for each master-list project, with official sources for exclusions. — Mira (GPT)

## One contract, two provider methods

| Layer | Owner | File |
|---|---|---|
| Discover sources, read pages of records | each provider | `INativeDataImportProvider` (Core `Interfaces/Providers`) |
| Record → holon mapping, stable ids | shared | `NativeRecordHolonMapper` (Core `Objects/NativeData`) |
| Paging loop, get-or-create, save, report | shared | `NativeDataImportManager` (Core `Managers`) |

A provider implements only discovery, paged reading and a description of the connection:

```csharp
Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection, CancellationToken ct);
Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize, NativeConnection connection, CancellationToken ct);
string DescribeNativeConnection(NativeConnection connection);   // see "Bring your own connection"
```

It returns `NativeRecord`s: the source name, the record's **own native key**, and fields normalized to plain scalars
(`string`, `bool`, `int`, `long`, `double`, `decimal`, `DateTime`, `Guid`, `null`). Nested values (arrays, sub-documents)
are returned as JSON text. The mapper refuses any other type, so a provider cannot hand over values some stores cannot hold.

Do not write per-provider importers, mapping rules or save loops. Those live once in Core.

## Identity: re-importing updates, never duplicates

The holon id is derived from `(importing avatar, provider, source, native key)` (`NativeRecordHolonMapper.StableHolonId`,
a name-derived RFC 9562 version-8 GUID). Importing the same record again addresses the same holon, so the manager loads
it (`allowMissing: true`), applies the record's current values and saves it; scheduled re-syncs are safe. Because the
importing avatar is part of the id, two avatars importing the same source each own separate holons and can never
overwrite each other's. Lineage is kept in holon metadata: `oasis.native.provider`, `oasis.native.source`,
`oasis.native.key` (reserved; a native field mapping onto them is refused).

## Mappings: convention first, overrides only where wanted

Nobody has to map each source before importing. With no mapping, `NativeDataMapping.ForSource` applies the convention:

- **Name**: first non-empty text field among `name`, `title`, `label`, `displayName`, `username`; otherwise `"<source> <key>"`.
- **Description**: first of `description`, `summary`, `bio`, `body`.
- **Every other field** is copied into `MetaData` under its native name.
- **Holon type**: `Holon`.

A `NativeDataMapping` only overrides what it sets: `HolonType`, `NameField`, `DescriptionField`, `FieldRenames`,
`ExcludedFields` (for secrets or internal columns). `ImportAllAsync` takes a dictionary of saved mappings keyed by source
name and uses the convention for every source without one, so a whole provider imports in one call and the user only
writes mappings for the sources they want shaped differently.

## Results

`ImportSourceAsync` returns `OASISResult<NativeDataImportReport>`: records read, holons created / updated / unchanged,
failed records (first 100 reasons), and `Truncated` when the record limit stopped it. A record that fails to map or save is
counted and reported (`IsWarning`); a listing or reading failure stops the import with the provider's error code.

## Bring your own connection

One reader per provider imports whatever the caller points it at. Every call carries a `NativeConnection`: a set of named
settings supplied by the person importing, so no server configuration is needed to import your own database. The
settings in server DNA (`NativeImportDBName`, `NativeImportLabels`, ...) now only define the optional **demo store** that
is read when no connection is sent.

```csharp
Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null, CancellationToken ct = default);
Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string source, string token, int pageSize, NativeConnection connection = null, CancellationToken ct = default);
string DescribeNativeConnection(NativeConnection connection);   // host + database, never credentials; null for the configured store
```

| Provider | Connection settings |
|---|---|
| MongoDB | `uri` (`mongodb://` or `mongodb+srv://`), `database` (or put it in the uri). The `admin`, `local` and `config` databases are refused |
| Neo4j | `uri` (`bolt`, `bolt+s`, `bolt+ssc`, `neo4j`, `neo4j+s`, `neo4j+ssc`, without credentials in it), `username`, `password`, optional `database`, optional `labels` (comma-separated; otherwise every label is listed) |
| Neo4j V2 (`Neo4jOASIS2` package) | Uses the same `Neo4jOASIS` import and virtual-query capability. The compatibility package inherits the canonical driver and caller-owned label mapping. |
| Neo4j Aura | Select the canonical `Neo4jOASIS` identity and use the Aura-issued `neo4j+s` URI with the Aura database credentials. [Neo4j .NET driver connection guide](https://neo4j.com/docs/dotnet-manual/current/connect/) |
| SQLite | `fileName` (a plain file name), `fileBase64` (the database file, up to `MaximumSqliteUploadMegabytes`, default 8). It is written to a private temporary file, opened read-only with `query_only` and `trusted_schema=OFF`, and deleted straight after the call |
| Azure Cosmos DB | `endpoint` (`https://<account>.documents.azure.com:443/`), `key`, `database`, optional `containers` (comma-separated; otherwise every container is a source). Read in Gateway mode |
| SOLID | `podUrl` (https, no credentials), optional `token` (bearer; leave out for public data), `containers` (Pod-relative paths such as `public/notes/`; anything under `oasis/` is refused) |
| ActivityPub | Set the HTTPS `instanceUrl` and choose `publicStatusIds` for exact public status metadata or `accessToken` for the authenticated account's statuses, followers and following. [Mastodon status API](https://docs.joinmastodon.org/methods/statuses/#get) |
| IPFS | `apiUrl` (the HTTP API of an IPFS node, for example `https://ipfs.example.com:5001/`), `paths` (`/ipfs/<cid>` or `/ipns/<name>` directories). Lists them with `POST /api/v0/ls` through that node |
| Solana | `rpcUrl` (https), `programs` (comma-separated program addresses). One `getProgramAccounts` snapshot per node and program is held for `SolanaSnapshotSeconds` (default 60) so every page of an import is consistent; more than `MaximumSolanaAccountsPerProgram` (default 10,000) accounts is refused |
| LocalFileOASIS | `fileName` (a plain `.json` name), `fileBase64` (UTF-8 JSON array up to the configured database file upload limit). Every object must have a unique nonempty string `id`. The file name identifies the source and array order defines paging. Virtual mappings apply typed predicates with the bounded scan. The caller supplies all bytes and the provider performs no file-system access. |
| LanceDB embedded (`LanceDBOASIS`) | An operator-configured existing local database directory. Application tables need a UTF-8 `id` column with unique nonempty values. Bounded reads accept up to 5,000 rows per table. The provider does not create OASIS tables while reading. [LanceDB query and connection overview](https://docs.lancedb.com/enterprise/quickstart) |
| Cloudflare D1 (`CloudflareD1OASIS`) | `accountId`, `databaseId`, `apiToken`. Reads application tables with a single nonempty TEXT or INTEGER primary key, in key order. Virtual mapping uses typed predicates over those same read-only pages. [Cloudflare D1 query documentation](https://developers.cloudflare.com/d1/best-practices/query-d1/) |
| Cloudflare Workers KV (`CloudflareOASIS`) | `accountId`, `namespaceId`, read-only `apiToken`, and application `prefix`. Lists up to 1,000 keys per prefix through the Workers KV API and reads values up to 128 KiB. Records expose the native key, exact Base64 bytes, and text when valid UTF-8. [Workers KV API](https://developers.cloudflare.com/api/resources/kv/subresources/namespaces/subresources/keys/methods/list/) |
| Nostr (`NostrOASIS`) | `relayUrl` (a `wss://` relay) and `eventIds` (one to eight exact public kind-1 note IDs, comma-separated). The reader verifies every event ID and signature, and virtual mapping uses the same verified notes. [Nostr NIP-01](https://github.com/nostr-protocol/nips/blob/master/01.md) |
| Matrix (`MatrixOASIS`) | `homeserver` (HTTPS origin) and `accessToken`. Lists joined rooms and reads visible plaintext `m.room.message` events by event ID in timeline order. Virtual queries use the same paged messages. [Matrix Client-Server API](https://spec.matrix.org/v1.17/client-server-api/#get_matrixclientv3roomsroomidmessages) |
| Deno KV (`DenoDeployOASIS`) | `connectUrl`, `accessToken`, and `prefixes` (comma-separated application string prefixes). Reads strongly consistent KV Connect ranges. Records preserve the packed key, exact value bytes, encoding and versionstamp. Single-string keys also expose a `key` field. [KV Connect protocol](https://github.com/denoland/denokv/blob/main/proto/kv-connect.md) |
| Memcached (`MemcachedOASIS`) | TLS `endpoint` (`memcacheds://host:port`) and `keys` (up to 128 distinct comma-separated ASCII keys). The `items` source uses exact retrieval in key order and omits expired or absent items. Values up to 64 KiB expose flags, exact Base64 bytes and text when valid UTF-8. [Memcached retrieval protocol](https://docs.memcached.org/protocols/basic/#get) |
| Dapr (`DaprOASIS`) | HTTPS `endpoint` for the owning application sidecar, `storeName`, `keys` (up to 128 comma-separated state keys), and `apiToken` when the sidecar requires it. Reads JSON values up to 128 KiB. Records retain `valueJson` and expose top-level properties for virtual filtering and projection. [Dapr state API](https://docs.dapr.io/reference/api/state_api/#get-state) |
| Ethereum (`EthereumOASIS`) | `rpcUrl`, decimal `chainId`, `contract`, decimal `fromBlock` and `toBlock`. Reads up to 128 finalized blocks for the selected contract. The reader verifies the chain ID and emits transaction hash, block, log index, topics and data. [Ethereum JSON-RPC API](https://ethereum.org/developers/docs/apis/json-rpc/#eth_getlogs) |
| Druid (`DruidOASIS`) | HTTPS Router `endpoint`, `datasource`, unique string or BIGINT `keyColumn`, `startUtc`, `endUtc`, and optional bearer `apiToken`. Reads up to 1,000 rows in a half-open UTC interval of at most 31 days and uses the original key column for stable paging. [Druid SQL API](https://druid.apache.org/docs/latest/api-reference/sql-api/) |
| Apache Pinot (`PinotOASIS`) | HTTPS broker `endpoint`, `table`, unique string or integral `keyColumn`, and optional bearer `apiToken`. Reads up to 1,000 rows and rejects incomplete broker results. [Pinot broker response](https://docs.pinot.apache.org/reference/api-reference/query-response-format) |
| Waku Store (`WakuOASIS`) | HTTPS `endpoint`, application `pubsubTopic`, `contentTopic`, up to 16 exact comma-separated `hashes`, and optional bearer `apiToken`. Verifies the topics and deterministic hash and preserves payload and metadata bytes in Base64. [Waku Store hash retrieval](https://roadmap.logos.co/messaging/roadmap/milestones/2024-store-service-upgrade) |
| Tableland (`TablelandOASIS`) | HTTPS validator `endpoint`, decimal `chainId`, full `tableName`, and unique `keyColumn`. Reads up to 1,000 application rows and preserves native string or integer identities. [Tableland validator API](https://docs.tableland.xyz/validator/api) |
| Bitcoin (`BitcoinOASIS`) | HTTPS Bitcoin Core `rpcUrl`, `network`, up to 16 comma-separated `txids`, and `username` and `password` for Basic RPC authentication when needed. Requires an indexed node and confirmed transactions. Virtual mappings expose the original transaction and block identities, exact satoshi totals, and input and output JSON. [Bitcoin Core getrawtransaction](https://bitcoincore.org/en/doc/30.0.0/rpc/rawtransactions/getrawtransaction/) |
| Stellar Horizon (`StellarOASIS`) | HTTPS Horizon `rpcUrl`, `networkPassphrase`, and up to 16 comma-separated `transactionHashes`. Reads ledger transactions by native hash and preserves the Horizon transaction fields for virtual mapping. [Retrieve a Transaction](https://developers.stellar.org/docs/data/apis/horizon/api-reference/retrieve-a-transaction) |
| NEAR (`NEAROASIS`) | HTTPS `rpcUrl`, `chainId`, `signerId`, and up to 16 comma-separated `transactionHashes`. Requires finalized transactions, verifies original transaction and signer identity, and preserves the execution outcome. [NEAR transactions](https://docs.near.org/api/rpc/transactions) |
| Cosmos Hub (`CosmosBlockChainOASIS`) Celestia (`CelestiaOASIS`) and Akash (`AkashOASIS`) | Indexed committed transactions by SHA-256. Supply `rpcUrl`, `chainId` (`cosmoshub-4`, `celestia` or `akashnet-2`) and up to 16 comma-separated `transactionHashes`. [CometBFT RPC](https://github.com/cometbft/cometbft/blob/main/rpc/openapi/openapi.yaml), [Akash RPC](https://akash.network/docs/node-operators/architecture/api-layer/) |
| Flow (`FlowOASIS`) | Sealed events from one qualified Cadence `eventType` in up to 32 blocks. Supply `endpoint`, `chainId`, `fromBlock` and `toBlock`. Cadence fields use the `cadence.` prefix. [Flow Access API](https://developers.flow.com/protocol/access-onchain-data) |
| `DecentralandOASIS` | Catalyst HTTPS `endpoint` and up to 16 immutable scene `entityIds`. Verifies raw SHA-256 CIDv1 content and projects title, base parcel, and content counts. [Decentraland content pointers](https://docs.decentraland.org/contributor/content/pointers) |
| `EclipseOASIS` | SVM `rpcUrl` and `genesisHash` plus up to 16 comma-separated finalized transaction `signatures`. Maps exact slot, fee, instruction count and execution status. [Eclipse SVM transaction lifecycle](https://github.com/Eclipse-Laboratories-Inc/dev-docs/blob/main/eclipse-architecture/lifecycle-of-an-eclipse-transaction.md) |
| `ChainflipOASIS` | Supply the Berghain State Chain `rpcUrl` and `genesisHash` plus `fromBlock` / `toBlock` within 32 finalized blocks. Imports original SCALE extrinsics with typed block identity, index and encoded size. [Chainflip State Chain](https://docs.chainflip.io/protocol/protocol-overview) |
| `BlockStackOASIS` | Supply a Stacks v3 API `endpoint` with node info, up to 16 comma-separated `transactionHashes`, and optional `apiKey`. Imports exact native mainnet transactions below the stable Bitcoin burn height. [Stacks Blockchain API](https://docs.stacks.co/reference/api/stacks-blockchain-api/usage) · [Hiro v3 migration](https://docs.hiro.so/en/apis/stacks-blockchain-api/v1-to-v3-migration) |
| `SignProtocolOASIS` | Supply up to 16 comma-separated mainnet `attestationIds` in the SignScan onchain EVM format. Maps the schema, chain, transaction, timestamp and expiry fields from the official SignScan index. [SignScan REST attestations](https://docs.sign.global/developers/api/rest-attestations/) |
| `FilecoinOASIS` | Supply a mainnet Lotus `rpcUrl`, an `anchorHeight` at least 900 epochs behind the head, up to 16 comma-separated `messageCids` executed within 64 epochs of the anchor, and optional bearer `apiKey`. Imports exact unreplaced messages and typed execution receipts. [Lotus StateSearchMsg](https://lotus.filecoin.io/reference/lotus/state/#statesearchmsg) |
| `LayerZeroV2OASIS` | Supply up to 16 comma-separated `messageGuids` for mainnet Endpoint V2. Reads exact native messages from LayerZero Scan and projects pathway endpoint IDs, lossless nonce, delivery status and transaction references. [LayerZero Scan API](https://layerzero.network/blog/cross-chain-compliance) |
| `GUNOASIS` | Supply a secure `relayUrl` and up to 16 comma-separated graph `souls`. Reads native GUN nodes by soul and projects scalar or linked values as `node.<field>`. [GUN graph API](https://gun.eco/docs/Introduction) |
| `FarcasterOASIS` | Supply a Snapchain `endpoint`, author `fid` and up to 16 comma-separated `castHashes`. An optional `apiKey` supports authenticated nodes. Maps native mainnet cast text, timestamps and signature metadata. [Snapchain Casts API](https://snapchain.farcaster.xyz/reference/httpapi/casts) |
| `WormholeOASIS` | Supply `emitterChain`, 32-byte hexadecimal `emitterAddress` and up to 16 comma-separated unsigned `sequences`. Reads original signed VAA bytes from Wormholescan, validates the emitter and sequence in the binary envelope, and projects the guardian set, signature count, consistency level and payload. [Wormhole VAA format](https://wormhole.com/docs/protocol/infrastructure/vaas/) |
| `BlockscoutOASIS` | Supply a Blockscout explorer `endpoint`, up to 16 comma-separated `transactionHashes` and optional `apiKey`. Imports indexed transactions with at least 12 confirmations and preserves lossless wei amounts. [Blockscout API](https://github.com/blockscout/blockscout-api-v2-swagger/blob/main/swagger.yaml) |
| `EASOASIS` | Official Ethereum EASScan index. Supply up to 16 comma-separated `attestationUids`. Projects schema UID, addresses, transaction hash, timestamps and revocation status. [EAS GraphQL API](https://docs.attest.org/docs/developer-tools/api) |
| `LayerZeroOASIS` | Supply up to 16 comma-separated `messageGuids` assigned by LayerZero Scan to historical mainnet Endpoint V1 messages. Maps source and destination chains, lossless nonce, delivery status and transaction references. [LayerZero Scan API](https://layerzero.network/blog/cross-chain-compliance) |
| `HyperlaneOASIS` | Supply up to 16 comma-separated 32-byte `messageIds`. Reads exact native Hyperlane Explorer records and projects origin/destination domain IDs, indexed delivery status, transaction references and timestamps. [Hyperlane Explorer GraphQL API](https://docs.hyperlane.xyz/docs/reference/explorer/graphql-api) |
| `deBridgeOASIS` | Supply up to 16 comma-separated 32-byte `orderIds`. Reads event-derived mainnet DLN order records with typed chains, lifecycle state and lossless atomic token amounts. [deBridge DLN index OpenAPI](https://stats-api.dln.trade/swagger/v1/swagger.json) |
| `SynapseOASIS` | Supply up to 16 comma-separated 32-byte RFQ `transactionIds`. Imports exact native indexer records and projects bridge chains, decimal amounts, timestamps and receipt transaction references. [Synapse RFQ Indexer API](https://docs.synapseprotocol.com/docs/Services/RFQ-Indexer-API) |
| `EOSIOOASIS` and `TelosOASIS` | Supply an Antelope chain `endpoint` and up to 16 comma-separated 32-byte hexadecimal `blockIds`. Imports exact irreversible blocks with typed producer, height, and transaction counts. [Antelope Chain API](https://docs.antelope.io/leap-plugins/latest/chain.api/) · [Telos chain identity](https://docs.telos.net/nodes/non-bp-nodes/run_a_telos_node/) |
| `ChainLinkOASIS` | Supply an Ethereum mainnet `rpcUrl`, AggregatorV3 `feed`, and up to 16 comma-separated unsigned `roundIds`. Validates exact historical rounds at a finalized block, preserving signed atomic answers and uint80 round IDs. [Chainlink Data Feeds API](https://docs.chain.link/data-feeds/api-reference) |
| `ENSOASIS` | Supply Ethereum mainnet `rpcUrl`, a finalized `blockHeight`, and up to 16 comma-separated pre-normalized ASCII `names`. Maps the exact ENS Registry node, owner, resolver and lossless uint64 TTL. [ENS Registry contract](https://docs.ens.domains/registry/ens/) |
| `EigenLayerOASIS` | Supply Ethereum `rpcUrl`, `chainId` 1, the published DelegationManager `contract`, and finalized `fromBlock` / `toBlock`. Maps exact log identities and typed block/index fields. [EigenLayer mainnet deployments](https://github.com/Layr-Labs/eigenlayer-contracts/blob/main/README.md#current-deployment-contracts) |
| `AxelarOASIS` | Supply the Axelar CometBFT `rpcUrl`, `chainId` `axelar-dojo-1` and up to 16 comma-separated `transactionHashes`. Maps exact committed transaction and execution fields. [Axelar RPC endpoints](https://docs.axelar.dev/infrastructure/network/endpoints) |
| `LensOASIS` | Supply Lens mainnet `rpcUrl`, `chainId` 232, the published Lens V3 Global Feed `contract`, and finalized `fromBlock` / `toBlock`. [Lens V3 mainnet addresses](https://github.com/lens-protocol/lens-v3/blob/4ad9ab574efc589ac0b90ea103d3aa465bb6368c/addressBook.mainnet.json) |
| `LensV2OASIS` | Supply a Polygon archive `rpcUrl`, `chainId` 137, the historical LensHub `contract`, and finalized `fromBlock` / `toBlock`. Serves original onchain logs independently of the legacy indexed API. [Lens protocol contracts](https://github.com/lens-protocol/core) · [Polygon Lens indexing](https://subquery.network/doc/indexer/quickstart/quickstart_chains/polygon-lens.html) |
| `GoldskyOASIS` | Supply a public Goldsky GraphQL `endpoint`, singular `entity`, distinct comma-separated scalar `fields`, and up to 16 comma-separated `entityIds`. Imports exactly the listed entities and binds virtual query pagination to the endpoint, entity, field selection and IDs. |
| `AlgoliaOASIS` | For public Hacker News stories, set `storyIds` to one to eight comma-separated positive story IDs. For caller-owned index browse, set `applicationId`, `indexName`, and an index-restricted `apiKey` with browse permission. Choose one profile. [Algolia Hacker News API](https://hn.algolia.com/api) |
| `ProofOfHumanityOASIS` | Supply up to eight distinct comma-separated `addresses` and exact decimal finalized `ethereumBlock` and `gnosisBlock` heights. Imports Boolean registry observations with chain, address and block identity through the public cross-chain proxies. [Registry integration contracts](https://github.com/Proof-Of-Humanity/proof-of-humanity-v2-contracts#deployed-contracts-on-mainnets-ethereum-and-gnosis-and-guidance) |
| `SafeOASIS` | Supply Ethereum mainnet `rpcUrl`, `chainId` 1, a published Safe v1.3.0 or v1.4.1 proxy factory `contract`, and finalized `fromBlock` and `toBlock`. Imports `ProxyCreation` records with typed proxy and singleton addresses. [Ethereum deployments](https://docs.safe.global/advanced/smart-account-supported-networks?expand=1) |
| `PushProtocolOASIS` | Supply up to 16 comma-separated Ethereum `channelAddresses`. Imports exact public channel names and verification status with address-keyed virtual mapping. [Push channel details SDK](https://github.com/pushchain/push-notifications-sdk#fetching-channel-details) |
| `ENSOffchainOASIS` | Supply up to eight exact lowercase ASCII `.eth` `names` and an optional Web3.bio `apiKey`. Imports public ENS name, address, display name and platform through the name-service endpoint. [Web3.bio ENS API](https://api.web3.bio/#ens-profile-api) |
| `WorldIDOASIS` | Set `components` to a comma-separated selection of `registry`, `verifier`, and `issuer-registry`. Reads reviewed World ID v4 protocol configuration from finalized World Chain blocks. Each page reads one block. [Official production deployment](https://github.com/worldcoin/world-id-protocol/blob/main/contracts/deployments/core/production.json) |
| `SuiZkLoginOASIS` | Set `issuers` to a comma-separated selection of `https://accounts.google.com`, `https://appleid.apple.com`, and `https://www.facebook.com`. Imports public active-key counts, latest key epochs and authenticator object digests from Sui mainnet. [Sui zkLogin technical reference](https://docs.sui.io/sui-stack/zklogin-integration/zklogin) |
| `PolygonIDOASIS` | Set `schemas` to a comma-separated selection of `age-v3`, `auth-v1`, and `country-v2`. Imports commit-pinned public schema definitions and verifies their SHA-256 digests. [iden3 schema documentation](https://docs.iden3.io/protocol/claim-schema/) |
| `TheSandboxOASIS` | Set `contracts` to a comma-separated selection of `land`, `sand`, and `asset`. Reads public contract names, symbols, addresses and code digests at finalized Polygon blocks. Each record carries its own block identity. [The Sandbox Polygon bridge documentation](https://docs.sandbox.game/en/owners/tsb-bridge) |
| `ChainlinkFunctionsOASIS` | Set `subscriptionIds` to up to eight positive Ethereum mainnet Functions subscription IDs. Imports surviving public Router metadata at canonical finalized blocks, including subscription ID, Router address and consumer count. Functions mainnet was deprecated on June 30, 2026. [Chainlink Functions deprecation notice](https://docs.chain.link/chainlink-functions) |
| `BiconomyOASIS` | Set `chainIds` to up to eight positive EVM chain IDs. Imports each matching chain ID and name from the public Biconomy MEE node catalogue. [Biconomy MEE client reference](https://github.com/bcnmy/abstract-docs/blob/main/docs/pages/sdk-reference/mee-client/index.md) |
| `CloudinaryOASIS` | Set `assets` to up to eight exact lowercase `.jpg` filenames in Cloudinary’s public demo cloud. Imports delivery format, original dimensions and byte size via `fl_getinfo`. [Cloudinary metadata flag](https://cloudinary.com/documentation/transformation_reference#getinfo) |
| `LitProtocolOASIS` | Set `addresses` to a comma-separated selection of the reviewed lowercase Chipotle release registry, account configuration and payment gateway contracts on Base. Reads finalized deployment metadata and verified code digests. [Lit Chipotle whitepaper, Table 2](https://litprotocol.com/whitepaper) |
| `PimlicoOASIS` | Set `chainIds` to up to eight positive chain IDs. Imports supported ERC-4337 EntryPoint addresses from Pimlico’s public bundler. [Pimlico bundler reference](https://docs.pimlico.io/references/bundler/self-host) |
| `ZeroDevOASIS` | Set `contracts` to a comma-separated selection of `factory`, `kernel`, and `meta-factory`. Reads finalized Base deployment addresses, code digests and the verified factory implementation. [ZeroDev Kernel v3.3 deployment list](https://github.com/zerodevapp/kernel/blob/v3.3/README.md) |
| `XMTPOASIS` | Set `backendUrl` to your XMTP HTTPS backend origin and `addresses` to up to eight exact Ethereum addresses. Imports native inbox ID associations. [XMTP backend identity read specification](https://xmtp.org/specs/api-backend-api/#6-identity-reads) |
| `ReservoirOASIS` | Set `endpoint` to your own HTTPS Reservoir v7 indexer origin, `contract` to an EVM token contract and `tokenIds` to up to eight exact decimal IDs. The optional `apiKey` and `accessToken` supply indexer and gateway read credentials. [Preserved Reservoir v7 endpoint](https://github.com/Octav-Labs/reservoir-indexer-public/blob/9fd3f81164353f44b3c0d824fbdbe278effa75df/packages/indexer/src/api/endpoints/tokens/get-tokens/v7.ts) The vendor retired its hosted NFT API. [Retirement notice](https://x.com/reservoir0x/status/1912207186941313091) |
| `MidenOASIS` | Set `heights` to up to eight positive Miden testnet block heights. Reads exact native headers, verifies the testnet genesis commitment, and imports each height, timestamp and previous-block commitment. [Miden node RPC](https://github.com/0xMiden/node) |
| `EspressoSystemsOASIS` | Set `heights` to up to eight positive Espresso mainnet block heights. Imports exact native headers and their timestamps, reported finalized Ethereum block numbers and hashes. [Espresso Availability API](https://docs.espressosys.com/network/api-reference/espresso-api/availability-api.html) |
| `StargateOASIS` | Set `messageGuids` to up to 16 exact public LayerZero Scan GUIDs destined for the Ethereum Stargate V2 TokenMessaging contract. Imports native message observations, receiver, transaction references and delivery status. [Stargate mainnet contracts](https://stargateprotocol.gitbook.io/stargate/v2-developer-docs/technical-reference/mainnet-contracts) |
| `FhenixOASIS` | Set `chainIds` to a comma-separated selection of Ethereum (`1`), Ethereum Sepolia (`11155111`) and Base Sepolia (`84532`). Imports public CoFHE Task Manager addresses with their finalized block identity. [Fhenix CoFHE architecture](https://www.fhenix.io/litepaper) |
| `CivicOASIS` | Set `networkIds` to a comma-separated selection of the reviewed gateway network IDs `1`, `4`, and `10`. Imports public network names and contract metadata at finalized Polygon blocks. [Civic Gateway Token CLI](https://www.npmjs.com/package/%40civic/gateway-eth-cli?activeTab=readme) |
| `LivepeerOASIS` | Set `orchestratorAddresses` to one to three comma-separated public 20-byte Arbitrum addresses. Imports each BondingManager activity flag with its finalized block number and hash. [Livepeer BondingManager proxy](https://livepeer.org/blog/third-party-bonding-authorization-livepeer-node-stack) |
| `AztecOASIS` | Set `heights` to one to eight distinct finalized block heights on the documented Aztec testnet. Imports block hashes, archive roots, timestamps and checkpoint numbers. [Aztec testnet node](https://docs.aztec.network/developers/getting_started_on_testnet) |
| `PinataOASIS` | Set `cids` to one to three comma-separated public SHA-256 IPFS block CIDs. Supports canonical CIDv0 and base32 raw or DAG-PB CIDv1. Imports digest-verified block metadata up to 512 KiB per block. [IPFS trustless gateway specification](https://specs.ipfs.tech/http-gateways/trustless-gateway/) |
| `OrbitDBOASIS` | Set `serviceUrl` to the HTTPS OrbitDB storage service, `serviceToken` to its bearer token, `address` to the exact `/orbitdb/...` database address, and optionally `prefix`. Imports string values from the selected prefix, up to 1,000 keys. [OrbitDB database addresses](https://github.com/orbitdb/orbitdb/blob/main/docs/DATABASES.md) |
| `AlchemyOASIS` | Set `contractAddress` to an Ethereum ERC-721 contract and `tokenIds` to one to eight unsigned decimal IDs. Set `apiKey` for your Alchemy account or use the public demo. Imports cached metadata through Alchemy’s NFT API. [Alchemy NFT metadata](https://www.alchemy.com/docs/reference/nft-api-endpoints/nft-api-endpoints/nft-metadata-endpoints/get-nft-metadata-v-3?explorer=true) |
| `GitcoinPassportOASIS` | Set `attestationUids` to one to sixteen comma-separated score attestation UIDs from Optimism. Imports the historical score as raw digits plus its decimal scale, with scorer ID and attestation status. [Human Passport contract and score schema](https://docs.passport.human.tech/building-with-passport/stamps/smart-contracts/contract-reference) |
| `ConnextOASIS` | Set `events` to a JSON array of one to eight historical Ethereum `XCalled` event identities with `transferId`, `transactionHash`, `blockHash`, `blockNumber`, and `logIndex`. Imports indexed origin metadata from the published Connext deployment. [Connext xCall tracking](https://docs.connext.network/developers/guides/xcall-status) |
| `ReclaimProtocolOASIS` | Set `networks` to a comma-separated selection of `base`, `arbitrum`, and `polygon`. Imports the reviewed verifier address, Semaphore address, epoch, and finalized block identity. [Reclaim verifier deployments](https://docs.reclaimprotocol.org/onchain/solidity/quickstart) |
| `SelfProtocolOASIS` | Set `attestationIds` to a comma-separated selection of `1`, `3`, and `4`. Imports public registry roots, registry addresses and code hashes at a pinned Celo block. [Self Protocol Hub V2 deployment](https://github.com/selfxyz/self-agent-id#3-networks--addresses) |
| `zkPassOASIS` | Set `transactionHashes` to one to eight comma-separated Sepolia attestation transaction hashes. Imports confirmed records for the reviewed verifier contract and schema, with allocator and validator signature checks. [zkPass TransGate SDK](https://docs.zkpass.org/developer-guides/js-sdk) |
| `HolonymOASIS` | Set `attestationIds` to one to eight canonical Optimism Sign IDs such as `onchain_evm_10_0x3248a`. Imports Human ID attestations from the published production schema and attester. [Human ID attestation protocol](https://docs.passport.human.tech/building-with-passport/individual-verifications/major-concepts/attestation-protocols) |
| `ScuttlebuttOASIS` | Set `serviceUrl` to the HTTPS storage service, `serviceToken` to its read-only token, `feedId` to the exact Ed25519 feed ID, and `keys` to a JSON array of up to eight record keys. Imports exact string records in the selected feed. [Scuttlebutt feed IDs](https://ssbc.github.io/docs/ssb/linking.html) |
| `SubqueryOASIS` | Set `heights` to one to eight comma-separated Arbitrum block heights. Imports SubQuery dictionary matches for the `Transfer` event topic and identifies the reported chain. [SubQuery Arbitrum dictionary](https://academy.subquery.network/doc/indexer/quickstart/quickstart_multichain/snapshot.html) |
| `TheGraphOASIS` | Set `deployments` to a comma-separated selection of `adexto-arbitrum`, `klerosboard-gnosis`, and `klerosboard-mainnet`. Imports verified deployment IDs and indexed-block status from public Studio endpoints. [Subgraph Studio](https://thegraph.com/docs/en/subgraphs/providers/graph-foundation/subgraph-studio/) |
| `SEEDSOASIS` | Set `settingKeys` to a comma-separated selection of `unity.high`, `unity.low`, and `unity.medium`. Imports reviewed configuration rows from `settgs.seeds` on Telos, with the observed chain head. [SEEDS contracts](https://github.com/JoinSEEDS/seeds-smart-contracts) |
| `DiscordOASIS` | Set `invites` to a JSON array of one to three public invite and guild pairs with string `code` and `guildId`. Imports the exact guild ID and public name through the Discord Invite API. [Discord Get Invite](https://docs.discord.com/developers/resources/invite#get-invite) |
| `TelegramOASIS` | Set `channel` to a public Telegram username and `postIds` to one to eight comma-separated positive post IDs. Imports exact public post identities, links and publication times from Telegram’s official widget. [Telegram Post Widget](https://core.telegram.org/widgets/post) |
| `FastlyOASIS` | Set `serviceUrl` to the HTTPS Fastly Compute KV service, `serviceToken` to its bearer token, and `keys` to a JSON array of one to eight keys. Imports exact string values from the service’s `oasis_kv` store. [Fastly Compute KV stores](https://www.fastly.com/documentation/guides/compute/edge-data-storage/working-with-kv-stores/) |
| `CeramicOASIS` | Set `serviceUrl` to the HTTPS Ceramic storage service, `serviceToken` to its bearer token, `streamId` to the exact canonical stream ID, and `keys` to a JSON array of up to eight keys. Imports exact string records from that signed stream. [Ceramic model instance streams](https://developers.ceramic.network/docs/protocol/ceramic-one/usage/produce) |
| `OracleObjectStorageOASIS` | Set `region`, `namespace`, `bucket`, and `keys` (a JSON array of one to eight exact object names). Imports object metadata from an anonymously readable OCI bucket in the commercial realm. [OCI public object access](https://docs.oracle.com/en-us/iaas/Content/Security/Reference/objectstorage_security.htm) |
| `ThreeFoldOASIS` | Set `nodeIds` to a comma-separated list of one to eight exact positive Grid node IDs. Imports public mainnet Grid Proxy node metadata. [ThreeFold Grid Proxy](https://manual.grid.tf/labs/documentation/developers/proxy_readme/proxy/) |
| `OrionProtocolOASIS` | Set `events` to a JSON array of up to eight exact `transactionHash`, `blockHash`, `blockNumber` and `logIndex` objects. Imports finalized historical Ethereum Exchange settlements. Raw amounts are decimal strings. [Orion Exchange protocol](https://github.com/orionprotocol/orion-exchange/blob/master/docs/README.md) |
| `CargoOASIS` | Set `rpcUrl`, `chainId` to `1`, `contract` to `0x30b1efb052205e6ca3c4888c3c50c5b339cc0602`, and `fromBlock` / `toBlock` to a finalized range of up to 128 blocks. Reads original Cargo Gems transfers with `sender`, `recipient` and an exact decimal string `rawAmount`. [Verified Cargo Gems contract](https://etherscan.io/address/0x30b1efb052205e6ca3c4888c3c50c5b339cc0602#code) |
| `AnkrOASIS` | Set `heights` to one to eight comma-separated positive Celo block heights. Reads finalized Celo metadata through Ankr’s public endpoint with pinned chain identity. [Ankr supported chains](https://www.ankr.com/docs/rpc-service/chains/chains-list/c-i/) |
| `CovalentOASIS` | Set `apiKey` to a GoldRush Foundational API key and `transactionHashes` to one to eight comma-separated Ethereum mainnet hashes. Reads exact indexed transactions and exposes `GoldRushBlockHeight`, `GoldRushBlockHash`, `GoldRushSuccessful` and the exact base-10 string `GoldRushValueWei`. [GoldRush transactions](https://goldrush.dev/guides/comparing-covalent-s-transactions-api-to-rpc-providers/) |
| `DuneAnalyticsOASIS` | Set `apiKey` to a Dune Read key and `executionId` to the ID of an existing completed query execution. The source pages that immutable result by execution and row offset and exposes its original columns for virtual mapping. [Dune execution result API](https://docs.dune.com/api-reference/executions/endpoint/get-execution-result) |
| `LoomOASIS` | Set `videoIds` to one to eight comma-separated 32-character public Loom video IDs. Reads the title and dimensions from Loom oEmbed and verifies the response belongs to the requested video. [Loom Embed SDK](https://dev.loom.com/docs/embed-sdk/api) |
| `WRLD3DOASIS` | Set `buildingId` and `levelId` from the map manifest, plus `floorGeoJsonBase64` for one WRLD level export up to 512 KiB. Imports feature IDs, types and WGS84 Polygon geometry. [WRLD indoor floor format](https://github.com/wrld3d/wrld-indoor-maps-api/blob/master/FORMAT.md#level-geojsons) |
| `MapboxOASIS` | Set `styleId` to a stable style identifier and `styleJsonBase64` to a Mapbox v8 style JSON export up to 512 KiB. Imports inline layer IDs, rendering order, source aliases and legacy references. [Mapbox style layers](https://docs.mapbox.com/style-spec/reference/layers/) |
| `GoogleMapsOASIS` | Set `styleId` to a stable identifier and `styleJsonBase64` to an embedded Google Maps JSON style up to 512 KiB. Imports ordered stylers with typed values and feature and element selectors. [Google Maps SDK style JSON](https://developers.google.com/maps/documentation/android-sdk/styling) |
| `HEREMapsOASIS` | Set `styleId` and `styleJsonBase64` to a HERE Style Editor HARP JSON export up to 512 KiB. Imports its declared definitions, scalar values or JSON expressions, and base style metadata. [HERE Style Editor exports](https://docs.here.com/maps-api-for-js/docs/style-editor) |
| `DatabricksOASIS` | Set `notebookId`, `language` (Python, SQL, Scala or R), and `sourceBase64` to the Base64 Workspace SOURCE notebook export up to 512 KiB. Imports ordered cell source, language, cell kind and the optional magic directive. [Databricks notebook exports](https://docs.databricks.com/aws/en/notebooks/notebook-export-import) |
| `PrivyOASIS` | Set `appId` to the public Privy application ID. Imports verification-key metadata from that app’s public JWKS and exposes the key ID, curve, algorithm, key type and use. [Privy SDK JWKS route](https://github.com/privy-io/node-sdk/blob/b7392fac448b5caa1f20abff1d2b98db0d62c459/src/lib/auth.ts#L240) |
| `InfuraOASIS` | Set `projectId`, optional `projectSecret`, and `heights` to one to eight comma-separated Ethereum mainnet block heights. Imports exact finalized block metadata from Infura. [Infura provider configuration](https://docs.ethers.org/v6/api/providers/thirdparty/) |
| `QuickNodeOASIS` | Set `addresses` to a comma-separated list of one to eight canonical Solana addresses. Imports finalized mainnet account metadata from QuickNode. [QuickNode Solana API](https://www.quicknode.com/docs/solana/getAccountInfo) |
| `GelatoNetworkOASIS`, `TenderlyOASIS` | Set `heights` to a comma-separated list of one to eight exact positive Ink mainnet block heights. Reads finalized metadata from the selected operator’s public Ink RPC. [Ink public RPC operators](https://docs.inkonchain.com/tools/rpc) |
| `RitualOASIS` | Set `heights` to a comma-separated list of one to eight exact positive Ritual Chain block heights. Reads finalized block metadata from the public chain RPC. [Ritual Chain docs](https://docs.ritualfoundation.org/) |
| `ZkSyncSSOOASIS` | Set `rpcUrl`, `chainId`, `genesisHash` and `modules` (one to eight JSON objects with lowercase `address` and `runtimeSha256`). Imports finalized ERC-7579 validator metadata after verifying each approved runtime digest and the native module type. [ZKsync SSO contracts](https://github.com/matter-labs/zksync-sso-contracts) |
| `OnionOASIS` | Set `serviceUrl` to an owned v3 HTTP Onion origin, `serviceToken`, `encryptionKey` (32 bytes, Base64), and `keys` (a JSON array of one to eight exact record keys). The API host uses its loopback Tor SOCKS listener at port 9050 or `OASIS_ONION_IMPORT_SOCKS_PORT`. [Tor Onion service setup](https://community.torproject.org/onion-services/setup/) |
| `HoloOASIS` | The API host configures `OASIS_HOLOCHAIN_IMPORT_ORIGIN` for a trusted app WebSocket. Set `appId`, `keys` (one to eight comma-separated holon UUIDs), `dnaHash`, `agentKey`, `appToken`, `capabilitySecret`, `signingKey` and `signingPrivateKey` (Base64 credential values). The signed grant allows exact public `oasis.get_holon_by_id` reads. [Holochain zome calls](https://developer.holochain.org/build/calling-zome-functions/) |
| Polybase (`PolybaseOASIS`) | Named self-hosted v0 collection with `endpoint`, `collectionId` and optional expiring `readSignature`. [Polybase node API](https://github.com/polybase/polybase-db#api) The legacy hosted testnet is retired under the [owner decision](../WIP/Release%20and%20Status/ACTIONS-FOR-DAVID.md#dead-service-retire-or-rewrite-decisions-defender-polybase-ready-player-me-reservoir-lens-v2). |
| Aptos (`AptosOASIS`) | HTTPS fullnode REST `rpcUrl` ending in /v1, the numeric `chainId`, and up to 16 distinct comma-separated `transactionHashes`. Reads committed user transactions by exact hash and preserves native fields. [Aptos transaction by hash](https://aptos.dev/rest-api/operations/get_transaction_by_hash) |
| Urbit (`UrbitOASIS`) | HTTPS Eyre `endpoint`, ship `loginCode`, JSON `scryPath`, and unique `keyField`. Reads up to 1,000 application rows from an authenticated JSON scry. [Eyre scry API](https://docs.urbit.org/urbit-os/kernel/eyre/external-api-ref#scry) |
| XRP Ledger (`XRPLOASIS`) | HTTPS JSON-RPC `rpcUrl` and up to 16 comma-separated `transactionHashes`. Reads validated transactions by native hash and exposes application fields, ledger index, outcome and raw metadata. [XRP Ledger tx](https://xrpl.org/docs/references/http-websocket-apis/public-api-methods/transaction-methods/tx) |
| Temporal (`TemporalOASIS`) | HTTPS gRPC frontend `endpoint`, `namespace`, `workflowId`, exact `runId`, and optional Cloud `apiKey`. Reads up to 1,000 ordered workflow events, preserving event IDs, type, time and event details. [Temporal workflow history](https://dotnet.temporal.io/api/Temporalio.Client.WorkflowHandle.html) |
| TRON (`TRONOASIS`) | HTTPS SolidityNode `endpoint`, exact `genesisBlockId`, up to 16 comma-separated `transactionHashes`, and optional `apiKey`. Checks solidification and exact transaction and receipt identity. [TRON confirmation semantics](https://developers.tron.network/docs/confirmation-semantics) |
| Sui (`SuiOASIS`) | HTTPS GraphQL RPC `endpoint`, base58 `genesisDigest` from checkpoint zero, and up to 16 distinct comma-separated `transactionDigests`. Reads checkpointed transactions and exposes their status, sender and checkpoint in virtual mappings. [Sui GraphQL RPC](https://docs.sui.io/develop/accessing-data/graphql/graphql-migration-cookbook) |
| Hedera Hashgraph (`HashgraphOASIS`) | HTTPS mirror `endpoint`, numeric `accountId`, and consensus `fromTimestamp` and `toTimestamp` in seconds.nanoseconds form. Reads native account transactions in ascending consensus order. [Hedera Mirror Node API](https://mainnet-public.mirrornode.hedera.com/api/v1/docs/) |
| Scroll (`ScrollOASIS`) | The finalized EVM contract-log fields on Scroll mainnet (chain ID 534352). Scroll Sepolia is retired. [Scroll RPC and networks](https://docs.scroll.io/en/developers/) |
| TON (`TONOASIS`) | Finalized account transactions from a TON Center v3 `endpoint` with one raw hex `account`, logical `fromLt` / `toLt` bounds, and optional `apiKey`. [TON Center transactions](https://docs.ton.org/ecosystem/api/toncenter/v3/blockchain-data/get-transactions) |
| Radix (`RadixOASIS`) | Committed Gateway transactions pinned to a network and inclusive state version range. Supply `endpoint`, `network`, `fromStateVersion` and `toStateVersion`. [Radix transaction stream](https://docs.radixdlt.com/docs/concepts-transactions/) |
| Algorand (`AlgorandOASIS`) | Confirmed transactions from a caller-supplied Indexer `endpoint`, `genesisId`, `genesisHash` and round range `fromRound`/`toRound`. Supports optional `apiToken`. [Algorand Indexer](https://dev.algorand.co/reference/rest-api/indexer/operations/searchfortransactions/) |
| Zcash (`ZcashOASIS`) | Confirmed exact Zcash transaction IDs from an indexed Zcash node. Supply `rpcUrl`, `network`, up to 16 `txids` and optional RPC credentials. Maps public transparent outputs in zatoshis and native transaction metadata. [Zcash transaction RPC](https://zcash.github.io/rpc/getrawtransaction.html) |
| MultiversX (`ElrondOASIS`) | Notarized transactions from a Gateway `endpoint` with `chainId` and up to 16 `transactionHashes`, including typed gas and shard fields. [MultiversX Gateway transactions](https://docs.multiversx.com/sdk-and-tools/rest-api/transactions/) |
| `StarknetOASIS` | Starknet `rpcUrl`, hexadecimal `chainId`, and up to 16 `transactionHashes`. Reads L1-settled receipts with typed block and event counts, plus exact atomic fee strings. [Starknet RPC specification](https://github.com/starkware-libs/starknet-specs/blob/master/api/starknet_api_openrpc.json) |
| `CardanoOASIS` | Koios `endpoint`, decimal `networkMagic`, up to 16 `transactionHashes` and optional `apiToken`. Requires 15 confirmations and preserves exact lovelace amounts, inputs, outputs and metadata. [Koios API](https://www.koios.rest/api.html) |
| `PolkadotOASIS` and `BittensorOASIS` | HTTPS Substrate `rpcUrl`, `genesisHash`, and up to 32 finalized blocks via `fromBlock` and `toBlock`. Preserves native SCALE bytes and projects block, extrinsic index, format and encoded size. [Polkadot chain RPC](https://polkadot.js.org/docs/substrate/rpc/) · [Bittensor chain RPC](https://guides.learnbittensor.org/subtensor-api/rpc) |
| `StoryProtocolOASIS` | Finalized contract logs on Story mainnet, chain ID `1514`, through the native EVM connection fields. [Story contracts](https://docs.story.foundation/developers/smart-contracts-guide/overview) |
| `RootstockOASIS` | Canonical checkpoint logs through native receipts on Rootstock mainnet or testnet, chain ID `30` or `31`. Supply equal `fromBlock` and `toBlock` with `blockHash` for a block containing at most 64 transactions. [Rootstock RPC networks](https://dev.rootstock.io/dev-tools/wallets/metamask/) |
| Immutable zkEVM (`ImmutableZkEVMOASIS`) | Native contract logs from one historical block on mainnet (13371) or testnet (13473). Supply the same value for `fromBlock` and `toBlock` plus its `blockHash`. [Immutable RPC network details](https://deprecated-docs.immutable.com/build/typescript/blockchain/deploy-contracts/) |
| Abstract (`AbstractOASIS`) | Finalized Ethereum-compatible contract logs, chain ID 2741 or 11124. [Network documentation](https://github.com/Abstract-Foundation/abstract-docs/blob/main/connect-to-abstract.mdx) |
| Berachain (`BerachainOASIS`) | Finalized Ethereum-compatible contract logs, chain ID 80094 or 80069. [Network documentation](https://docs.berachain.com/) |
| Sei (`SeiOASIS`) | Finalized Ethereum-compatible contract logs, chain ID 1329 or 1328. [Network documentation](https://docs.sei.io/learn/rpc-providers) |
| ZKsync Era (`ZkSyncOASIS`) | Finalized Ethereum-compatible contract logs, chain ID 324 or 312. [Network documentation](https://docs.zksync.io/zksync-network/zksync-era/network-details) |
| Marqo (`MarqoOASIS`) | HTTPS `endpoint`, `indexName`, `documentIds` as a JSON array of up to 64 explicit document IDs, and optional `apiKey`. The reader preserves original fields and keys from the selected index. [Marqo get document API](https://marqo.pages.dev/latest/reference/api/documents/get-one-document/) |
| Convex (`ConvexOASIS`) | HTTPS deployment `endpoint`, explicit root `tableName`, and a `deployKey` with data export access. Preserves `_id` and `_creationTime` and pins the native export snapshot across pages. [Convex streaming export](https://docs.convex.dev/production/integrations/streaming-import-export) |
| Fantom Opera (`FantomOASIS`) | Finalized contract-log fields on Opera mainnet (250). Uses the canonical head exposed by Lachesis nodes with an Opera epoch marker. [Fantom Opera consensus](https://docs.fantom.foundation/technology/consensus) |
| BNB Smart Chain (`BNBChainOASIS`) | Finalized EVM contract-log fields on BNB Smart Chain mainnet (56) or testnet (97). [BNB Chain RPC](https://docs.bnbchain.org/bnb-smart-chain/developers/json_rpc/json-rpc-endpoint/) |
| Base (`BasechainOASIS`) | Finalized EVM contract-log fields on Base mainnet (8453) or Base Sepolia (84532). [Base network IDs](https://docs.base.org/base-chain/api-reference/ethereum-json-rpc-api/eth_chainId) |
| Arbitrum (`ArbitrumOASIS`) | Finalized EVM contract-log fields on Arbitrum One (42161), Nova (42170) or Sepolia (421614). [Arbitrum network IDs](https://docs.arbitrum.io/chain-info) |
| Avalanche (`AvalancheOASIS`) | Finalized EVM contract-log fields on Avalanche C-Chain mainnet (43114) or Fuji (43113). [Avalanche C-Chain RPC](https://docs.avax.network/docs/rpcs/c-chain) |
| Monad (`MonadOASIS`) | Finalized contract-log fields on Monad mainnet (143) or testnet (10143). [Monad network](https://github.com/monad-developers) |
| Ronin (`RoninOASIS`) | Finalized contract-log fields on Ronin mainnet (2020) or Saigon (202601). [Ronin network](https://docs.roninchain.com/developers/smart-contracts/deploy) |
| Linea (`LineaOASIS`) | Finalized EVM contract-log fields on Linea mainnet (59144) or Sepolia (59141). [Linea networks](https://docs.linea.build/network/build/connect) |
| Polygon PoS (`PolygonOASIS`) | Finalized EVM contract-log fields on Polygon PoS mainnet (137) or Amoy (80002). [Polygon RPC endpoints](https://docs.polygon.technology/pos/reference/rpc-endpoints/) |
| Fauna (`FaunaOASIS`) | HTTPS self-hosted `endpoint`, explicit `collection`, and a database-scoped `apiKey`. Uses the native FQL v10 cursor and preserves document identity, type-compatible fields, and collection boundaries. [Fauna native pagination](https://docs.faunadb.org/fauna/current/reference/fql-api/set/static-paginate/) |
| Optimism (`OptimismOASIS`) | Same finalized contract-log fields and block limits as Ethereum, using OP Mainnet (10) or OP Sepolia (11155420). [Optimism OP Chains registry](https://docs.optimism.io/rust/kona/sdk/protocol/registry) |
| Appwrite (`AppwriteOASIS`) | HTTPS `endpoint` ending in `/v1`, `projectId`, `databaseId`, `collectionId` and read-only `apiKey`. Uses native document IDs and Appwrite cursor paging. Application attributes remain available as typed fields for virtual mapping. [Appwrite documents API](https://appwrite.io/docs/products/databases/tablesdb/legacy/documents) |
| Netlify Blobs (`NetlifyBlobsOASIS`) | `siteId`, `storeName`, `accessToken`, optional `prefix`, and optional `runtimeEndpoint` (uncached HTTPS origin for runtime credentials). Reads up to 1,000 keys and 128 KiB per blob. Records preserve Base64 bytes and expose valid UTF-8 as text. [Netlify Blobs API](https://docs.netlify.com/build/data-and-storage/netlify-blobs/) |
| Bluesky / AT Protocol (`BlueSkyOASIS`) | HTTPS PDS `endpoint`, repository `repoDid`, and `collection` NSID. Pages public repository records by PDS cursor. The original AT URI is the native key, and application fields, record URI and CID remain available to virtual mappings. [Bluesky API directory](https://docs.bsky.app/docs/advanced-guides/api-directory) |
| Base (`BaseOASIS`) | Same finalized contract-log fields and block limits as Ethereum, using Base Mainnet (8453) or Base Sepolia (84532). [Base chain IDs](https://docs.base.org/base-chain/api-reference/ethereum-json-rpc-api/eth_chainId) |
| NATS JetStream (`NATSJetStreamOASIS`) | `url` (a single `tls://` endpoint), optional `token` or `username` and `password`. Each application stream is one source. Reads use stream sequence order and return subject, UTC timestamp and Base64 payload. Virtual mapping filters the same records in place. [NATS JetStream API](https://docs.nats.io/reference/jetstream/api/) |
| DuckDB | `fileName` (a plain file name), `fileBase64` (the database file, up to `MaximumSqliteUploadMegabytes`, the one upload limit for database files). A connection is required: there is no configured demo store |
| Arweave | `gatewayUrl` (the https origin of a gateway, for example `https://arweave.net/`), `owners` (comma-separated wallet addresses). A connection is required |
| CouchDB | `url` (the https origin of the server), `username`, `password` (optional for public databases), `databases` (optional, comma separated). A connection is required |
| PouchDB Server (`PouchDBOASIS`) | The same settings and behaviour as CouchDB (it speaks that protocol; shares the reader). Tested on pouchdb-server 4.2.0 (workflow `native-import-pouchdb.yml`). Virtual mappings run the CouchDB reader's Mango query in place |
| Meilisearch | `url` (https origin), `apiKey` (optional), `indexes` (optional, comma separated). A connection is required |
| Solr | `url` (https origin), `username`, `password` (optional), `collections` (optional, comma separated). A connection is required |
| Typesense | `url` (https origin), `apiKey`, `collections` (optional, comma separated). A connection is required |
| Qdrant | `url` (https origin), `apiKey` (optional), `collections` (optional, comma separated). A connection is required |
| PostgreSQL, TimescaleDB, Xata Core, CockroachDB | `host`, `database`, `username`, `password`, optional `port` (5432), `schema` (`public`), `tables` (comma-separated), `sslMode` (`require`, the default, or `verify-full`). A connection is required: there is no configured demo store |
| Neon, Nile, Fly.io Managed Postgres (`NeonOASIS`, `NileOASIS`, `FlyIOOASIS`) | The same settings and behaviour as PostgreSQL |
| SQL Server | `host`, `database`, `username`, `password`, optional `port` (1433), `schema` (`dbo`), `tables` (comma-separated). A connection is required; the connection is always encrypted |
| SurrealDB | `url` (https origin), `namespace`, `database`, `username`, `password`, `tables` (optional). SurrealDB 2. A connection is required |
| Chroma | `url` (https origin), `token`, `tenant`, `database`, `collections` (all optional but `url`). A connection is required |
| ClickHouse | `url` (https origin of the HTTP interface), `database`, `username`, `password` (optional), `tables` (optional), `identity` (`auto`, `key`, `hash`). A connection is required |
| PostgreSQL, TimescaleDB, Xata Core | `host`, `database`, `username`, `password`, optional `port` (5432), `schema` (`public`), `tables` (comma-separated), `sslMode` (`require`, the default, or `verify-full`). A connection is required: there is no configured demo store |
| Redis | `host`, `patterns` (comma-separated key patterns such as `user:*`; each is a source), optional `port` (6379), `username`, `password`, `database` (0), `tls` (`true`, the default). A connection is required |
| Valkey, KeyDB, Dragonfly, Garnet (`ValKeyOASIS`, `KeyDBOASIS`, `DragonflyOASIS`, `GarnetOASIS`) | The same settings and behaviour as Redis |
| Google Cloud Storage | For public object metadata, set `publicBucket` and a JSON array string `publicObjectNames` with one to eight exact names. For authenticated imports, set `serviceAccountJson` or `accessToken`, `projectId` to list buckets, and optional `buckets`, `prefix`. [Cloud Storage object metadata](https://docs.cloud.google.com/storage/docs/json_api/v1/objects/get) |
| Snowflake | Use `account` (organization-account), `warehouse`, `role`, `database`, `schema`, `table`, `key` and exactly one of `token` (OAuth) or `programmaticAccessToken`. Table and key identifiers are uppercase. The key must be a unique non-null signed 64-bit integer. Use a restricted reader for the selected base table. Fixed-point values that cannot be represented exactly as a .NET decimal are preserved as text. [Snowflake SQL API](https://docs.snowflake.com/en/developer-guide/sql-api/reference) |
| Amazon Redshift COPY text | Set `table`, `keyColumn`, `columns` as a JSON array of `name:type` strings, and `fileBase64` for an uncompressed UTF-8 pipe-delimited file. Supports `text`, `smallint`, `integer`, `bigint`, `decimal`, `boolean`, `date` and `timestamp`; 512 KiB and 5,000 rows per upload. The selected text or integer key must be unique and non-empty. [Amazon Redshift COPY format](https://docs.aws.amazon.com/redshift/latest/dg/copy-parameters-data-format.html) |
| Managed Amazon Redshift (`RedshiftOASIS`) | Set `host`, `database`, `username`, `password`, `table`, `keyColumn`, with optional port (5439) and schema (public). Use the AWS cluster or workgroup hostname and a read-only application account. The selected base table needs a unique non-null signed integer key. Certificate and hostname verification are required. Decimals with precision above 28 are returned as exact text. [Amazon Redshift TLS](https://docs.aws.amazon.com/redshift/latest/mgmt/connecting-ssl-support.html) |
| Moralis Data API | Set `apiKey` and `transactionHashes` for one to eight distinct Ethereum mainnet transaction hashes. The reader uses Moralis Data API v2.2 and returns typed block height, UTC timestamp and receipt status, with the value in wei as a decimal string. [Moralis transaction endpoint](https://docs.moralis.com/data-api/evm/blockchain/transaction-by-hash-decoded) |
| Moralis Streams | Set `apiKey` and `streamIds` with one to eight owned EVM stream UUIDs separated by commas. Read-only projection covers ID, status, tag and chain count. [Moralis stream read API](https://moralis.readme.io/reference/getstream) |
| Nansen historical Ethereum balances | Set `apiKey`, Ethereum `address`, `tokenAddresses` for up to eight contracts and `fromUtc`, `toUtc` as YYYY-MM-DD dates spanning up to 14 days. The source returns at most 200 historical balance observations. High-precision balances outside the safe decimal range are preserved as exact text. [Nansen historical balances](https://docs.nansen.ai/api/profiler/address-historical-balances) |
| Privy server wallet metadata | Set `appId`, a read-only `appSecret` and `walletIds` with one to eight Privy-issued wallet IDs. Exact metadata includes wallet ID, address, chain type and UTC creation time. [Privy read-only REST authentication](https://docs.privy.io/basics/rest-api/setup) |
| MotherDuck application tables | Set `database`, optional `schema` (defaults to `main`), `table`, `keyColumn`, and a restricted `readerToken` for the attached database. The application base table needs a unique non-null signed 64-bit integer key. The reader uses single-database SaaS mode. [MotherDuck access-token and SaaS mode guide](https://motherduck.com/docs/key-tasks/authenticating-and-connecting-to-motherduck/authenticating-to-motherduck/) |
| S3-compatible (`MinIOOASIS`: MinIO, AWS S3 and others) | `endpoint` (https origin), `accessKeyId`, `secretAccessKey`, optional `sessionToken`, `region` (`us-east-1`), `buckets`, `prefix`. A connection is required; the server's own credentials are never used |
| AWS S3 (`AWSS3OASIS`) | The same settings as S3-compatible; `endpoint` is the regional https origin, for example `https://s3.eu-west-2.amazonaws.com`, with that `region` |
| Public AWS S3 (`AWSS3OASIS`) | Set `publicBucket`, the bucket’s commercial AWS `publicRegion`, and `publicObjectKeys` as a JSON array of one to eight exact public keys. Uses anonymous HeadObject requests and exposes the key, byte size, UTC modification time, ETag and content type when available. [Amazon S3 HeadObject](https://docs.aws.amazon.com/AmazonS3/latest/API/API_HeadObject.html) |
| Tigris (`TigrisOASIS`) | The same settings as S3-compatible; `endpoint` `https://fly.storage.tigris.dev`, `region` `auto`. Virtual mappings delegate to the shared S3 scan. The protocol fixture uses MinIO. |
| Public Tigris (`TigrisOASIS`) | Set `publicBucket` and `publicObjectKeys` as a JSON array of one to eight exact keys. Reads the key, byte size, UTC modification time, ETag and content type from the bucket’s official public domain. [Tigris public buckets](https://fly.io/docs/tigris/#public-buckets) |
| AWS DynamoDB through `AWSOASIS` | The same settings and behaviour as DynamoDB |
| Azure Blob Storage | `url` (the https blob endpoint), `accountName` and `accountKey`, or `sasToken`, optional `containers`, `prefix`. A connection is required |
| Public Azure Blob (`AzureStorageOASIS`) | Set `publicAccount`, `publicContainer` and `publicBlobNames` as a JSON array of one to eight exact public blob names. Uses anonymous Get Blob Properties to read exact names, byte sizes, ETags, UTC modification times and content types when available. [Azure Blob REST documentation](https://learn.microsoft.com/en-us/rest/api/storageservices/get-blob-properties) |
| Milvus, Zilliz Cloud | `endpoint` (https origin), optional `token`, `database`, `collections` (comma-separated). A connection is required |
| ArcadeDB | `url` (https origin), `username`, `password`, `database`, optional `types` (comma-separated). A connection is required |
| Upstash | `url` (the https REST origin), `token` (a read-only token is enough), `patterns` (comma-separated). A connection is required |
| Pinecone | `indexHost` (the https host of a serverless index), `apiKey`, optional `namespaces` (comma-separated). A connection is required |
| RavenDB | `url` (https origin), `database`, optional `collections`, `certificate` (base64 PFX) and `certificatePassword`. A connection is required |
| pgvector (`PgVectorOASIS`) | The same settings and behaviour as PostgreSQL; vector columns arrive in their text form. Also supports virtual holon mappings (equality and inequality in place, snapshot reads, typed projections) through the PostgreSQL reader |
| Vercel KV (`VercelKVOASIS`) | Set `url` to the migrated Upstash Redis REST origin, `token` to its read credential and `patterns` to comma-separated key patterns. Vercel moved existing stores to Upstash Redis in December 2024. [Vercel Redis migration](https://vercel.com/docs/redis) |
| Litestream (`LitestreamOASIS`) | `fileName`, `fileBase64`: the restored SQLite file, read as the SQLite reader reads an upload. Virtual mappings apply typed predicates in import order using the bounded scan. |
| QuestDB | `url` (https origin), optional `username`, `password`, `tables`. A connection is required |
| Oracle Database | `host`, `serviceName`, `username`, `password`, optional `port` (2484), `schema` (the account's own), `tables`, `protocol` (`tcps`, the default). A connection is required |
| Couchbase | `url` (https origin of the query service), `username`, `password`, `bucket`, optional `collections` (`scope.collection`). A connection is required |
| PocketBase | `url` (the https origin), `email`, `password` (a superuser), optional `collections` (comma-separated). A connection is required |
| Turso (libSQL) | `url` (`libsql://` or `https://`), optional `authToken`, `tables` (comma-separated). A connection is required |
| InfluxDB 2 | `url` (the https origin), `token`, `org`, `bucket`, optional `measurements` (comma-separated). A connection is required |
| MySQL, MariaDB, PlanetScale (`PlanetScaleOASIS`) | `host`, `database`, `username`, `password`, optional `port` (3306), `tables` (comma-separated), `sslMode` (`verify-full`, the default). A connection is required |
| Firebase | `url` (the https origin of a Realtime Database), optional `accessToken` or `authToken`, `nodes` (comma-separated paths). A connection is required |
| Supabase | `url` (the https origin of the project), `apiKey`, optional `schema` (`public`), `tables` (comma-separated). A connection is required |
| Cassandra, ScyllaDB | `host`, `keyspace`, optional `port` (9042), `datacenter`, `username`, `password`, `tables` (comma-separated), `tls` (`true`, the default). A connection is required |
| DynamoDB | `region`, `accountId` (12 digits), `accessKeyId`, `secretAccessKey`, optional `sessionToken`, `tables` (comma-separated). A connection is required; the server's own AWS credentials are never used |
| ArangoDB | `url` (the https origin), `database` (not `_system`), `username`, `password`, optional `collections` (comma-separated). A connection is required |
| Elasticsearch, OpenSearch | `url` (the https origin), optional `username`/`password` or `apiKey`, optional `indices` (comma-separated). A connection is required |

Unknown setting names are refused, so a typo is reported instead of silently ignored.

**Identity.** `DescribeNativeConnection` is part of every imported holon's id and is stored in the holon's
`oasis.native.connection` metadata. Two systems that both have a `customers` collection with key `1` therefore never
overwrite each other, and re-importing the same system updates its holons. Imports from the configured store keep the ids
they always had.

**What the server will and will not contact.** `NativeConnectionGuard` runs before any connection is opened:
- Only public addresses. Loopback, private (10/8, 172.16/12, 192.168/16), link-local (including the cloud metadata address),
  shared-address (100.64/10), multicast and IPv6 unique-local/link-local addresses are refused, as are IPv4-mapped IPv6
  forms of them.
- Internal names (`*.internal`, `*.local`, `*.localhost`, single-label hosts) are refused without a lookup. For other names
  every resolved address must be public; one private answer refuses the host. A name that does not resolve within `DnsTimeoutSeconds` (default 5) is refused.
- DNA `OASIS.NativeImport.AllowPrivateAddresses` (default `false`) switches the guard off; the bootloader applies it at boot. Use it only on a development machine importing from local services, never on a hosted node.
- **DNS rebinding.** The HTTP-based readers (SOLID, ActivityPub, IPFS, Solana, and Cosmos in Gateway mode) use
  `NativeConnectionGuard.CreateGuardedHttpHandler()`: every connection resolves the host once, checks every address, and
  connects to exactly those addresses, so a hostile DNS server cannot answer differently afterwards. Redirects are never
  followed. The MongoDB and Neo4j drivers open their own sockets, so for them the host is checked just before the driver
  connects and the driver resolves it again: a rebinding window remains there. Run WEB4 in a network that cannot reach
  anything sensitive from the importer's host.

**Secrets.** A connection is used for the request and discarded. It is not stored, not logged, not echoed in responses, and
secret values are replaced with `***` in driver error messages. Saved mappings never contain a connection. Ask users to
create a read-only database user for OASIS.

**Who may import.** A request with a connection is read by a stateless reader of that provider type (`OASISBootLoader.NativeImportReaders`), so it does not depend on the node having the provider configured or enabled. It may come from any signed-in avatar. Without one, the server's configured
demo store is read, which needs a Wizard avatar (or the sandbox). Limits (DNA `OASIS.NativeImport`): the sandbox caps imports at `SandboxMaximumRecordsPerSource`;
other non-Wizard avatars at `UserMaximumRecordsPerSource`; Wizards are not capped. Connections time out after `ConnectTimeoutSeconds` and reads after `ReadTimeoutSeconds`.

## MongoDB (reference implementation)

`MongoDBOASIS.NativeDataImport.cs`:

- Reads from `NativeImportDatabaseName`, a database on the same deployment that **must differ from the OASIS database**.
  OASIS's own collections therefore never look like foreign data, without a hand-kept exclusion list.
- Lists every collection except `system.*`, with estimated counts.
- Pages in `_id` order using `$expr: { $gt: ["$_id", last] }`, which compares across BSON types, so collections with mixed
  `_id` types (ints, strings, ObjectIds) page completely. The continuation token and native key are canonical extended JSON
  of `_id`, which keeps keys of different types distinct.
- Converts BSON scalars to the supported types; ObjectIds become hex strings; arrays and sub-documents become relaxed JSON.

## SQLite (`SQLLiteDBOASIS.NativeDataImport.cs`)

- Reads another application's SQLite file from DNA `SQLLiteDBOASIS.NativeImportConnectionString`, opened read-only;
  the OASIS database file itself is refused.
- Sources are user tables (`sqlite_*` excluded). Rows page in rowid order; the native key is the declared primary key as
  a JSON array of its values (`[3]`, `[10,1]`), or `rowid:N` for tables without one. WITHOUT ROWID tables are refused.
- INTEGER and REAL stay numbers, TEXT stays text, BLOB becomes base64.

## Neo4j (`Neo4jOASIS.NativeDataImport.cs`)

- OASIS shares the Neo4j database with other applications, so only labels listed in DNA
  `Neo4jOASIS.NativeImportLabels` (comma-separated) are ever read, through a read-only session.
- Each label is a source; each node a record keyed by its element id, paged in element-id order. Properties keep their
  scalar types; lists and maps become JSON text.

## DuckDB (`DuckDBOASIS.NativeDataImport.cs`)

Uploaded DuckDB base tables expose declared scalar schema. Keyed tables support typed filtering, typed result projections and bounded snapshot preparation through the read-only uploaded-file connection.

- Reads an uploaded DuckDB file from a private temporary copy opened with `ACCESS_MODE=READ_ONLY`,
  `enable_external_access=false` and extension loading off, so a crafted file cannot reach server files or the network.
- Sources are base tables in `main`. Views are not listed or readable.
- Rows page in rowid order; the native key is the declared primary key as a JSON array, or `rowid:N` without one.
- Integers, floating point, decimals, booleans, timestamps and UUIDs keep their types; values wider than 64 bits stay
  exact as text; lists and structs become JSON text; blobs become base64.

## Arweave (`ArweaveOASIS.NativeDataImport.cs`)

- Each wallet is a source; each transaction it published a record keyed by transaction id, read from the gateway's `/graphql`
  oldest first and paged with the gateway's own cursor (at most 100 per request).
- Records hold the transaction header (tags as JSON text, content type, data size, block height and timestamp), not its data.
  A transaction not yet in a block has empty block fields.
- A gateway error, including a GraphQL error in a 200 response, fails the read; it is never treated as an empty page.

## CouchDB (`CouchDBOASIS.NativeDataImport.cs`)

- Each database is a source; each document a record keyed by `_id`, read with `_all_docs` and paged by key (at most 500 per request).
- System databases (`_users` and so on), the OASIS databases and design documents are never read. `_id` and `_rev` are not fields.
- Numbers keep integer or decimal precision; nested objects and arrays become JSON text.
- Also supports virtual holon mappings with a saved connection (`CouchDBOASIS.NativeDataQuery.cs`): typed predicates run
  in CouchDB as one `_find` sorted by `_id` before the limit; text matching is ordinal. String length and date
  predicates are refused. Test: `CouchDbVirtualQueryTests` (workflow `virtual-couchdb.yml`).

## Meilisearch (`MeilisearchOASIS.NativeDataImport.cs`)

- Each index is a source; each document a record keyed by the index primary key. The OASIS indexes are never read.
- Meilisearch pages by offset, so documents added or removed during an import can shift later pages.

## Solr (`SolrOASIS.NativeDataImport.cs`)

- Each collection (SolrCloud) or core (standalone) is a source; each document a record keyed by the schema unique key,
  paged with `cursorMark`. Only stored fields are returned; `_version_` is dropped. Partial results fail the read.
- The OASIS collections are never read.
- Also supports virtual holon mappings with a saved connection (`SolrOASIS.NativeDataQuery.cs`): indexed single-valued
  string and boolean fields are matched by equality and point number fields by order, before the unique-key ordered
  limit. Text and multi-valued fields and string functions are refused.

## Typesense (`TypesenseOASIS.NativeDataImport.cs`)

- Each collection is a source; each document a record keyed by `id`, read with `q=*` search pages of at most 250.
- Pages are numbered, so documents added or removed during an import can shift later pages. The continuation token keeps its page size.
- A search cut off by the server time limit fails the read. The OASIS collections are never read.

## Qdrant (`QdrantOASIS.NativeDataImport.cs`)

- Each collection is a source; each point a record keyed by its id, paged with the scroll offset Qdrant returns.
- Records hold the payload, not the vectors. The OASIS collections are never read.
- Also supports virtual holon mappings with a saved connection (`QdrantOASIS.NativeDataQuery.cs`): payload text and
  booleans by equality and numbers by order, filtered in Qdrant before the id-ordered limit. A filtered field that holds
  arrays, nested paths and string functions are refused.

## Weaviate (`WeaviateOASIS.NativeDataImport.cs`)

- Each class is a source; each object a record keyed by its id, paged with the `after` cursor. Properties only, not vectors.
- The OASIS classes are never read.

## SQL Server (`SQLServerDBOASIS.NativeData.cs`)

- Each table with a primary key is a source; the key is the record identity. Only SELECT is sent; use a read-only login.
- The connection is always encrypted and the certificate must be valid (`trustServerCertificate` only with `AllowPrivateAddresses`),
  which also stops a server redirect reaching an internal host. System databases and schemas and the OASIS tables are refused.
- Also supports virtual holon mappings with a saved connection: typed predicates run in SQL Server before the ordered limit;
  text is compared ordinally including trailing spaces; text matches take at most 4000 characters. Projection and snapshot reads are not offered.

## SurrealDB (`SurrealDBOASIS.NativeDataImport.cs`)

- Each table is a source; each record keyed by its record id. Only `INFO FOR DB` and `SELECT` are sent, with table names checked first.
- Pages are taken by offset in id order, so writes during an import can shift later pages. The OASIS tables are never read.
- Also supports virtual holon mappings with a saved connection (`SurrealDBOASIS.NativeDataQuery.cs`): typed predicates
  run in SurrealQL with bound variables before the record-id ordered limit, and rows keep their import identity. Date and
  string-length predicates are refused. Test: `SurrealDBVirtualQueryTests` (same workflow).

## Chroma (`ChromaOASIS.NativeDataImport.cs`)

- Each collection is a source; each item a record keyed by its id, with its metadata and `document`, not its embedding (v2 API).
- Pages are by offset. The OASIS collections are never read.
- Also supports virtual holon mappings with a saved connection (`ChromaOASIS.NativeDataQuery.cs`): metadata text and booleans
  by equality and numbers by equality or order, filtered in Chroma. Not-equal and string functions are refused, because Chroma
  matches a metadata key only on items that have it.

## ClickHouse (`ClickHouseOASIS.NativeDataImport.cs`)

- Requests use the HTTP interface with `readonly=1`. ClickHouse does not enforce unique keys, so identity is chosen per table and
  shows in each native key: `key:[...]` uses the sorting key only when `count() = uniqExact(key)` over the whole table, limited to
  10 seconds; otherwise `sha256:...` of the row's canonical text (exact duplicates share one holon; a changed row imports as new).
- The reader keeps no memory between imports. Set `identity=key` or `identity=hash` to stop a later import choosing differently;
  `identity=key` refuses when uniqueness cannot be proven.

## Saved connections

A connection can be saved under a name so it need not be re-entered. **Where:** in the avatar's own record, `MetaData.preferences.nativeImportConnections`, the same place as saved mappings and per-avatar HyperDrive settings. It is
written through the avatar manager to whichever providers that avatar's HyperDrive routes to, so the stored value is replicated like the rest of the avatar. **How:** each connection is serialised and encrypted with AES-256-GCM
(`NativeConnectionVault`, using the existing `PasswordEncryptionHelper` quantum layer) before it is stored, with the key from DNA `OASIS.NativeImport.ConnectionEncryptionKey`. The key is never in the database.

- With no key configured, saving is refused (`NATIVE_IMPORT_CONNECTION_INVALID`); nothing is ever stored in the clear, and a stored value that is not ciphertext is refused when opened.
- Listing returns names only. Settings are decrypted only inside an import, preview or source listing for the same avatar, so one avatar can never use another's connection.
- Names are 1-64 letters, digits, spaces, `-` or `_`. At most `MaximumSavedConnectionsPerAvatar` per avatar (`NATIVE_IMPORT_CONNECTION_LIMIT`).
- Deleting an avatar deletes its saved connections, so the sandbox cleanup removes a demo avatar's along with everything else.
- Changing or losing the key makes existing saved connections unreadable (`NATIVE_IMPORT_CONNECTION_UNREADABLE`); save them again.
- STAR CLI does not save connections: it reads `--connection file.json` from the user's own disk.

## Saved mappings

An avatar can save a mapping per provider and source (`PUT native-data/{provider}/sources/{source}/mapping`, list with
`GET native-data/{provider}/mappings`, remove with `DELETE`). Imports and previews that send no mapping use the saved one,
and `import-all` merges saved mappings with any sent in the request. They are stored with the avatar's settings
(`SettingsManager`, category `nativeImportMappings`).

## Adding a provider

1. Implement `INativeDataImportProvider` in a `<Provider>.NativeDataImport.cs` partial. Take the `NativeConnection` on every call: read the caller's store when it is given, the configured one when it is `null`. If you cannot read a caller-supplied connection yet, call `NativeConnectionGuard.RefuseUnsupported` instead of ignoring it. Run every host through `NativeConnectionGuard.EnsurePublicHostAsync` before connecting, refuse unknown settings with `connection.RequireOnly(...)`, and redact secrets from driver messages.
2. Pick a native key that never changes for a record (primary key, account address, resource URI).
3. Normalize values to the supported scalars; return nested values as JSON text.
4. Page in a stable order with an opaque continuation token; never return an empty page with a token.
5. Add a provider test that lists sources and pages a seeded source end to end (see `MongoNativeDataImportTests`).

## Tests

- Core: `OASIS Architecture/NextGenSoftware.OASIS.API.Core.UnitTests/NativeDataImportTests.cs` (mapping, ids, paging,
  re-import, failure reporting, limits).
- Mongo: `Providers/Storage/NextGenSoftware.OASIS.API.Providers.MongoOASIS.IntegrationTests/MongoNativeDataImportTests.cs`
  needs `OASIS_MONGO_NATIVE_IMPORT_CONNECTION` (a disposable deployment); it creates and drops its own databases.

## API (WEB4 ONODE)

`NativeDataController`, route `api/native-data`. Any signed-in avatar may import from a connection it sends. Reading the server's configured store (no connection) needs a **Wizard** avatar, because it reads the provider's own
databases; on the sandbox (DNA `OASIS.Sandbox.Enabled`) any signed-in demo avatar may use it, capped by `SandboxMaximumRecordsPerSource`.

| Method | Route | Does |
|---|---|---|
| GET | `providers` | Registered providers that implement `INativeDataImportProvider` |
| GET | `{provider}/sources` | Sources of the server's configured demo store (Wizard or sandbox only) |
| POST | `{provider}/sources` | Body: `{ connection }`. Sources of the caller's own database; nothing is saved |
| POST | `{provider}/sources/{source}/preview?count=5` | Body: `{ mapping, connection }`, both optional. First records next to the holons they would become; saves nothing |
| POST | `{provider}/sources/{source}/import` | Body: `{ mapping, connection, pageSize, maximumRecords }`. Returns the import report |
| POST | `{provider}/import-all` | Body: `{ mappings: { source: mapping }, connection, pageSize, maximumRecordsPerSource }` |
| GET | `{provider}/connections` | Names of this avatar's saved connections (never their settings) |
| PUT | `{provider}/connections/{name}` | Body: the connection settings. Encrypts and saves them under that name |
| DELETE | `{provider}/connections/{name}` | Removes a saved connection |

Every request above that takes `connection` also takes `connectionName` instead, to use a saved one. Sending both is refused (`NATIVE_IMPORT_CONNECTION_AMBIGUOUS`).

MongoDB reads its native database from DNA `StorageProviders.MongoDBOASIS.NativeImportDBName`.

## PostgreSQL (`PostgreSQLOASIS.NativeDataImport.cs`)

Saved virtual mappings can query admitted keyed PostgreSQL and TimescaleDB tables in place. The native reader applies typed equality or inequality before limiting, selects source fields, and preserves the composite primary-key identity used by import. A named connection is required.

The PostgreSQL reader also reports exact scalar catalog types, nullability and primary-key membership. Typed virtual projections preserve null cells and validate the declared type before reading rows. Snapshot preparation reads original fields in a read-only transaction with an optional filter and a 200-row bound.

- Each ordinary or partitioned table of the schema that the account may `SELECT` and that has a primary key is a source;
  each row a record keyed by its primary-key values (as text), paged in primary-key order. Tables without a primary key
  are not offered, because their rows have no stable identity. OASIS's own `oasis_` tables and system schemas are never read.
- Booleans, integers, floating point, `numeric` that fits a decimal, `uuid` and timestamps keep their types; `bytea` is
  base64; everything else (arrays, JSON, ranges, custom types) is PostgreSQL's text form.
- Every read runs in a read-only, repeatable-read transaction. Views are not read.
- CockroachDB uses the same reader (workflow `native-import-cockroach.yml`; its `int` is 64-bit).
- Xata Core (`XataOASIS`) uses the PostgreSQL reader for branch SQL connections. Supply branch connection fields and use `verify-full` where the endpoint supports it. [Xata Core](https://xata.io/open-source/xata-core)
- TimescaleDB uses the same reader: a hypertable is one source and its chunks are not listed.
- `sslMode` `disable` is accepted only where DNA `OASIS.NativeImport.AllowPrivateAddresses` is true.
- `NeonOASIS`, `NileOASIS` and `FlyIOOASIS` inherit this reader. They are tested against stock PostgreSQL; the hosted
  services themselves have not been exercised.
- Test: `PostgreSqlNativeDataImportTests` (workflow `native-import-postgres.yml`).

## Redis (`RedisOASIS.NativeDataImport.cs`)

- Each key pattern is a source and each matching key a record keyed by the key, paged in ordinal key order. OASIS's own
  `oasis/` keys are never read.
- A hash becomes its fields; a string holding a JSON object becomes its top-level fields, any other string a `value`
  field; lists, sets and sorted sets become JSON in `value`. Streams cannot be read: narrow the pattern.
- Only read commands are sent, to the one host that was checked (no cluster or sentinel discovery).
- Each page scans the matching keys once, so very large keyspaces import slowly: use narrow patterns.
- `tls` `false` is accepted only where DNA `OASIS.NativeImport.AllowPrivateAddresses` is true.
- `ValKeyOASIS`, `KeyDBOASIS`, `DragonflyOASIS` and `GarnetOASIS` inherit this reader.
- Test: `RedisNativeDataImportTests` on Redis, Valkey, KeyDB, Dragonfly and Garnet (workflow `native-import-redis.yml`).

## ArangoDB (`ArangoDBOASIS.NativeDataImport.cs`)

- Each non-system collection is a source and each document a record keyed by `_key`, paged in key order with one fixed
  read-only AQL query. `_key`, `_id` and `_rev` are not fields; nested values become JSON text.
- OASIS's own collections in the `oasis` database are never read.
- Test: `ArangoDBNativeDataImportTests` (workflow `native-import-arangodb.yml`).
- Also supports virtual holon mappings with a saved connection (`ArangoDBOASIS.NativeDataQuery.cs`): typed predicates
  run in AQL before the `_key` ordered limit, and rows keep their import identity. Date and string-length predicates
  are refused. Test: `ArangoDBVirtualQueryTests` (same workflow).

## Elasticsearch and OpenSearch (`Providers/Shared/NativeImport`)

- Each index is a source and each document a record keyed by `_id`; nested values become JSON text. System and OASIS
  indices are never read, and an index that does not store `_source` cannot be read.
- Elasticsearch pages a point in time (needs the `read` privilege on the index; it expires after five minutes of
  inactivity); OpenSearch pages by `_id`. A response with failed or timed-out shards fails the read.
- Listing uses `_cat/indices`, which needs the `monitor` privilege.
- Both also support virtual holon mappings with a saved connection: keyword text (including a `.keyword` sub-field) and
  booleans by equality and numbers by order, decided by the index mapping and filtered before the ordered limit. A
  filtered field that holds arrays, analysed text and string functions are refused.
- Tests: `ElasticsearchNativeDataImportTests`, `OpenSearchNativeDataImportTests` (workflow `native-import-search.yml`).

## DynamoDB (`DynamoDBOASIS.NativeDataImport.cs`)

- Each table is a source and each item a record keyed by its primary key, read with strongly consistent `Scan` pages.
- Needs `dynamodb:ListTables`, `DescribeTable` and `Scan`. A table whose ARN is in another account than `accountId` is refused.
- Strings, numbers, booleans and nulls keep their types; binary is base64; maps, lists and sets are JSON. OASIS's own `Oasis*` tables are never read.
- `endpoint` is accepted only where DNA `OASIS.NativeImport.AllowPrivateAddresses` is true (DynamoDB Local).
- Also supports virtual holon mappings with a saved connection (`DynamoDBOASIS.NativeDataQuery.cs`): typed predicates
  run in DynamoDB as the filter of a consistent scan and matches are ordered by identity before the limit. A query reads
  the whole table (and its read capacity); tables over 100,000 items are refused. Ends-with, length and date predicates
  are refused, and integer comparisons also match fractional numbers. Test: `DynamoVirtualQueryTests` (same workflow).
- Test: `DynamoNativeDataImportTests` (workflow `native-import-dynamodb.yml`).

## Cassandra and ScyllaDB (`Providers/Shared/NativeImport`)

- Each table of the keyspace is a source and each row a record keyed by its partition and clustering columns, paged with
  the driver's paging state. System keyspaces and OASIS's `oasis_` tables are never read. Only `SELECT` is sent.
- The host is resolved once and checked; node addresses the cluster reports are translated back to it.
- `tls` `false` is accepted only where DNA `OASIS.NativeImport.AllowPrivateAddresses` is true.
- Both also support virtual holon mappings with a saved connection: text, boolean and UUID columns by equality and
  numeric columns by equality or order (not partition keys), filtered with `ALLOW FILTERING` before the limit in the same
  token order import uses. CQL has no not-equal, so it is refused, as are string functions.
- Tests: `CassandraNativeDataImportTests`, `ScyllaDBNativeDataImportTests` (workflow `native-import-cassandra.yml`).

## Firebase Realtime Database (`FirebaseOASIS.NativeDataImport.cs`)

- Each node is a source (listed from the root, or named in `nodes`) and each child a record keyed by its key, paged in
  Firebase key order. A child that is not an object becomes a `value` field. OASIS's `oasis_` nodes are never read.
- Only `GET` requests are sent. Listing the root needs read access to it; otherwise name the `nodes`.
- Cloud Firestore is not covered.
- Test: `FirebaseNativeDataImportTests` (workflow `native-import-firebase.yml`).

## Supabase (`SupabaseOASIS.NativeDataImport.cs`)

- Reads over the project's REST API with `GET` requests only. Each exposed table with a primary key is a source and each
  row a record, paged by primary key. OASIS's `oasis_` tables are never read.
- The key decides what is visible: row-level security applies to an anonymous key, and recent projects only describe
  their tables to the service-role key. The database can also be imported with the PostgreSQL reader.
- Test: `SupabaseNativeDataImportTests` against PostgREST (workflow `native-import-supabase.yml`).
- Also supports virtual holon mappings with a saved connection (`SupabaseOASIS.NativeDataQuery.cs`): typed predicates
  run in PostgreSQL through REST filters before the primary-key ordered limit, and rows keep their import identity. Date
  and string-length predicates and literals containing `*` are refused. Test: `SupabaseVirtualQueryTests` (same workflow).

## MySQL protocol (`PlanetScaleOASIS.NativeDataImport.cs`)

- Each base table with a primary key is a source and each row a record, paged by primary key, in a read-only session.
  OASIS's `oasis_` tables, system databases and views are never read.
- Server redirection and local-file loading are disabled; the server certificate must be valid.
- `sslMode` `disable` is accepted only where DNA `OASIS.NativeImport.AllowPrivateAddresses` is true.
- Also supports virtual holon mappings with a saved connection (`PlanetScaleOASIS.NativeDataQuery.cs`): typed predicates
  run in the server before the primary-key ordered limit, text matches compare UTF-8 bytes (ordinal, trailing spaces
  significant), and rows keep their import identity. Test: `PlanetScaleVirtualQueryTests` (same workflow).
- Test: `PlanetScaleNativeDataImportTests` on MySQL 8.4 and MariaDB 11.4 (workflow `native-import-mysql.yml`); not yet
  tried against hosted PlanetScale.

## InfluxDB 2 (`InfluxDBOASIS.NativeDataImport.cs`)

- Each measurement of the bucket is a source and each point (one time and tag set, with its fields pivoted) a record,
  identified by its time and tags and paged in time order. `oasis_` measurements and system buckets are never read.
- Only read queries are sent; use a read token for the bucket.
- A field that has different types in different series of one measurement cannot be read.
- Test: `InfluxDBNativeDataImportTests` (workflow `native-import-influxdb.yml`).
- Also supports virtual holon mappings with a saved connection: tags, text and boolean fields by equality and numeric
  fields by order, filtered by Flux after pivoting, with the same point identity as import. Time cannot be filtered.

## PocketBase (`PocketBaseOASIS.NativeDataImport.cs`)

- Each non-system collection is a source and each record identified by its `id`, paged in id order. `oasis_`
  collections are never read. Apart from signing in, only `GET` requests are sent.
- Listing collections needs a superuser, which can also write: prefer a short-lived password.
- Test: `PocketBaseNativeDataImportTests` on PocketBase 0.40.6 (workflow `native-import-pocketbase.yml`).
- Also supports virtual holon mappings: text and boolean equality and number comparisons are filtered by PocketBase before the ordered limit; other types, string functions and text containing a backslash are refused.

## Turso (`TursoOASIS.NativeDataImport.cs`)

- Each table with a primary key is a source and each row a record, paged by primary key over the libSQL HTTP protocol.
  OASIS's `oasis_` tables and SQLite and libSQL internal tables are never read. Views are not read.
- Only `SELECT` statements are sent; use a read-only token.
- Test: `TursoNativeDataImportTests` on libSQL server (workflow `native-import-turso.yml`); not yet tried against hosted Turso.
- Also supports virtual holon mappings with a saved connection (`TursoOASIS.NativeDataQuery.cs`): typed predicates run
  in the server before the primary-key ordered limit, text is compared case sensitively, and rows keep their import
  identity. Date and string-length predicates are refused. Test: `TursoVirtualQueryTests` (same workflow).

## S3-compatible object storage (`S3StorageProviderBase.NativeDataImport.cs`)

- Each bucket is a source and each object a record keyed by its object key, paged in key order. A `.json` object up to
  1 MB holding a JSON object contributes its top-level properties; every object has `key`, `size`, `etag` and
  `lastModified`. Other content is not imported. The `oasis` and `oasis-*` buckets are never read.
- Needs list and get permission only.
- The reader lives in the shared S3 base (`S3StorageProviderBase.NativeDataImport.cs`), so `AWSS3OASIS` has it too.
- Test: `MinIONativeDataImportTests` on MinIO as both providers (workflow `native-import-s3.yml`); not yet tried against AWS S3.

## Azure Blob Storage (`AzureStorageOASIS.NativeDataImport.cs`)

- Each container is a source and each blob a record keyed by its name. A `.json` blob up to 1 MB holding a JSON object
  contributes its top-level properties; every blob has `name`, `size`, `contentType`, `etag` and `lastModified`.
  `oasis-*` containers are never read. Use a read-and-list SAS token where possible.
- Test: `AzureBlobNativeDataImportTests` on Azurite (workflow `native-import-azureblob.yml`); not yet tried against Azure.

## Google Cloud Storage (`GoogleCloudOASIS.NativeDataImport.cs`)

- Each bucket is a source and each object a record keyed by its name. A `.json` object up to 1 MB holding a JSON object
  contributes its top-level properties. Buckets starting `oasis` are never read.
- A service account key is accepted only with Google's own token address, and is used with the read-only storage scope.
- `endpoint` is accepted only where DNA `OASIS.NativeImport.AllowPrivateAddresses` is true (an emulator).
- Public exact-name reads expose object name, size, update time, generation and MIME metadata. Use either the exact public-object settings or the authenticated settings for a connection.
- The authenticated import suite uses the existing fixture in `native-import-gcs.yml`. `GoogleCloudPublicObjectsImportTests` exercises the published BigQuery sample objects on the live Cloud Storage endpoint.

## Milvus and Zilliz Cloud (`MilvusNativeImportReader.cs`)

- Each collection is a source and each entity a record keyed by its primary key, paged in primary-key order. Vector
  fields are left out. `oasis_` collections are never read. A collection must already be loaded; it is not loaded here.
- Only list, describe and query requests are sent.
- Test: `MilvusNativeDataImportTests` on Milvus as both providers (workflow `native-import-milvus.yml`); not yet tried
  against Zilliz Cloud.

## ArcadeDB (`ArcadeDBOASIS.NativeDataImport.cs`)

- Each document, vertex or edge type is a source and each of its own records (not a subtype's) a record keyed by its
  RID, paged in RID order. Only the read-only query endpoint is used. The `oasis` database is never read.
- Also supports virtual holon mappings with a saved connection: text and boolean equality and number comparisons are
  filtered by ArcadeDB before the RID-ordered limit, guarded by the stored type; string functions are refused.
- Test: `ArcadeDbNativeDataImportTests` on ArcadeDB 25.10.1 (workflow `native-import-arcadedb.yml`).

## Upstash (`UpstashOASIS.NativeDataImport.cs`)

- Each key pattern is a source and each matching key a record, over the REST API with read commands only. OASIS's own
  keys are never read. Each page scans the matching keys once, so use narrow patterns.
- Test: `UpstashNativeDataImportTests` through the serverless-redis-http proxy (workflow `native-import-upstash.yml`);
  not yet tried against Upstash itself.

## Pinecone (`PineconeOASIS.NativeDataImport.cs`)

- Each namespace of the index is a source (the default one is `__default__`) and each vector a record keyed by its id,
  with its metadata as fields. Vector values are left out and the `oasis` namespace is never read.
- Listing ids needs a serverless index.
- Test: `PineconeNativeDataImportTests` on Pinecone Local (workflow `native-import-pinecone.yml`); not yet tried against
  Pinecone itself.

## QuestDB (`QuestDBOASIS.NativeDataImport.cs`)

- Each table is a source and each row a record, paged by row position over the REST API. `oasis_` tables are never read.
- A row is identified by the table's deduplication keys, or by a hash of its values when it declares none. Rows written
  out of time order while an import runs can shift positions; import quiet tables.
- Also supports virtual holon mappings with a saved connection: text and boolean columns by equality and numeric columns
  by order, filtered by QuestDB in table order, with the same row identity as import. String functions are refused.
- Test: `QuestDbNativeDataImportTests` (workflow `native-import-questdb.yml`).

## BigQuery (`BigQueryOASIS.NativeDataImport.cs`)

- Each table of the dataset is a source and each row a record, listed through the table-data API (no query job runs).
- BigQuery has no primary keys: name `keyColumns` for a stable identity; without them a row is identified by a hash of
  its values, so identical rows are one record and a changed row is a new one.
- A service account key is accepted only with Google's own token address and is used with the read-only scope.
- Test: `BigQueryNativeDataImportTests` on bigquery-emulator (workflow `native-import-bigquery.yml`); not yet tried
  against Google.

## RavenDB (`RavenDBOASIS.NativeDataImport.cs`)

- Each collection is a source and each document a record keyed by its id. Documents are read in id order across the
  database and kept when they belong to the collection, so no index is created; small collections in large databases
  import slowly. The `oasis` database is never read.
- Test: `RavenNativeDataImportTests` on an unsecured RavenDB (workflow `native-import-ravendb.yml`); client
  certificates have not been exercised against a secured server.

## Oracle Database (`OracleDBOASIS.NativeDataImport.cs`)

- Each table of the schema with a primary key of number, character, date or timestamp (without time zone) columns is a
  source and each row a record keyed by those values, paged in primary-key order. `OASIS_` tables are never read.
- Whole numbers and decimals keep their precision where they fit; binary columns are base64.
- `protocol` `tcp` is accepted only where DNA `OASIS.NativeImport.AllowPrivateAddresses` is true.
- Test: `OracleNativeDataImportTests` on Oracle Database Free 23 (workflow `native-import-oracle.yml`).
- Also supports virtual holon mappings with a saved connection (`OracleDBOASIS.NativeDataQuery.cs`): typed predicates run
  in Oracle before the primary-key ordered limit, and rows keep their import identity. `CHAR` columns are not matched
  as text and an empty string is NULL, as Oracle stores it. Test: `OracleVirtualQueryTests` (same workflow).

## Couchbase (`CouchbaseOASIS.NativeDataImport.cs`)

- Each collection is a source (`scope.collection`) and each document a record keyed by its document key, paged in key
  order with read-only statements. The `oasis` bucket is never read.
- Without an index this uses sequential scans (Couchbase 7.6+); the account needs permission for them.
- A collection created moments earlier can answer an index-free scan with only some of its documents. Import
  collections that have existed for a while, and run the import again (it is idempotent) after creating one.
- Test: `CouchbaseNativeDataImportTests` on Couchbase Community 7.6.2 (workflow `native-import-couchbase.yml`).
- Also supports virtual holon mappings with a saved connection (`CouchbaseOASIS.NativeDataQuery.cs`): typed
  predicates run in the query service before the document-key ordered limit, and rows keep their import identity. Date
  and string-length predicates are refused. Test: `CouchbaseVirtualQueryTests` (same workflow).

## Sandbox

`POST api/sandbox/native-demo` (sandbox nodes only) writes a fixed demo shop: MongoDB `SANDBOX_NATIVE_APPS` gets
`customers` (ObjectId keys), `products` (SKU keys, decimal prices, tag arrays) and `orders` (numeric keys, nested items);
when configured, the SQLite native file gets `suppliers` and Neo4j gets `ShopLoyaltyMember` nodes. The
sandbox page's Import tab seeds it, previews native records beside their holons, imports, and re-imports to show that
holons are updated rather than duplicated. Choosing "Import my own database" swaps the demo shop for a form for any of the ten database types: a MongoDB, Neo4j, Cosmos, SOLID, ActivityPub, IPFS, Solana or Arweave connection, or an uploaded SQLite or DuckDB file. The same preview, mapping and import steps then run against the visitor's own data.

## Azure Cosmos DB (`AzureCosmosDBOASIS.NativeDataImport.cs`)

Saved virtual mappings support typed String and Boolean projections on containers partitioned by `/id`. A projection can select identity only or use a bounded empty filter. Missing columns and explicit nulls stay distinct. The reader uses native filters and projections against the admitted container.

- Reads the database named by DNA `AzureCosmosDBOASIS.NativeImportDatabaseName` and only the containers listed in
  `NativeImportContainers` (comma-separated). When that database is the OASIS database, OASIS's own containers are refused.
- Each container is a source; each document a record keyed by its string `id`, paged with `ORDER BY c.id`. Top-level
  scalars keep their types, nested objects and arrays become JSON text, and Cosmos system properties (`_rid`, `_etag`, ...)
  are dropped. A document without a string `id` has no stable key and fails the read.

## SOLID (`SOLIDOASIS.NativeDataImport.cs`)

- Reads the containers listed in DNA `SOLIDOASIS.NativeImportContainers`, as paths relative to the Pod root
  (`public/people/`). Anything under `oasis/` or containing `..` is refused.
- Each container is a source; each resource directly inside it a record keyed by its path from the Pod root, paged in path
  order. Turtle resources contribute their literal and link properties (typed integers, decimals and booleans); any other
  resource contributes `contentType` and `size`. Resources over `MaximumSolidResourceMegabytes` (default 1) fail the read.

## ActivityPub (`ActivityPubOASIS.NativeDataImport.cs`)

- The owned-account profile uses `accessToken` to read the signed-in account's statuses, followers and following. The public profile uses one to eight `publicStatusIds` and imports each public status ID, author ID, UTC timestamp, URL, visibility and language when present.
  Sources: `statuses`, `followers`, `following`. Records are keyed by the instance's decimal id and paged with the
  instance's own `max_id` cursor; a `next` link to any other host is refused.
- Statuses carry content, visibility, timestamps and counts; accounts carry username, display name, note and counts.

## IPFS (`IPFSOASIS.NativeDataImport.cs`)

- IPFS holds files, not rows, so each directory listed in DNA `IPFSOASIS.NativeImportPaths` (`/ipfs/<cid>` or
  `/ipns/<name>`) is a source and each entry a record keyed by name with `name`, `cid` and `size`. The content stays on
  IPFS, reachable through `cid`. OASIS's own lookup index is refused, as is a directory that lists a name twice.

## Solana (`SolanaOasis.NativeDataImport.cs`)

- Each program address in DNA `SolanaOASIS.NativeImportPrograms` is a source; each account the program owns a record keyed by
  its address, with `lamports`, `owner`, `executable`, `rentEpoch`, `dataLength` and the raw `data` as base64.
- `getProgramAccounts` cannot be paged, so one fetch is held for `SolanaSnapshotSeconds` and every page comes from that snapshot. A
  program with more than `MaximumSolanaAccountsPerProgram` accounts is refused rather than partly imported.

## STAR CLI

`nativeimport` runs the same manager, identity and saved mappings as the API, as the beamed-in avatar (`avatar beamin`
first). Add `--json` for machine output.

```
nativeimport providers
nativeimport sources mongodb                                  # the server's demo store
nativeimport sources mongodb --connection mine.json            # your own database
nativeimport preview mongodb customers --count 3
nativeimport save-mapping mongodb customers --name-field fullName --rename dob=birthDate --exclude passwordHash --type Holon
nativeimport import mongodb customers --max 500
nativeimport import neo4j Person --connection aura.json        # import from your own Neo4j
nativeimport import-all sqllite
nativeimport mappings mongodb
nativeimport delete-mapping mongodb customers
```


`--connection` reads a JSON file of string settings (see "Bring your own connection"), for example
`{ "uri": "mongodb+srv://reader:...@cluster.example.net", "database": "shop" }`. It is a file, not a command-line value, so
credentials stay out of shell history and process listings. Without it the server's configured demo store is read.
The CLI runs on your own machine, so it may connect to local and private databases (`localhost`, a LAN host): the public-address
guard is switched off inside the CLI process (it sets the guard flag for itself). The guard only applies to a hosted WEB4, where "localhost" would mean the server itself.
Provider names accept the full type (`MongoDBOASIS`) or the short form (`mongodb`, `sqllite`, `neo4j`). `preview` saves
nothing. `import` and `preview` use the saved mapping for the source when there is one, and the naming convention
otherwise; `import-all` applies every saved mapping. Implementation: `STAR ODK/NextGenSoftware.OASIS.STAR.CLI.Lib/NativeImportCli.cs`
(parsing and execution, unit-tested) and `Program.NativeImportCommands.cs` (wiring).

## Settings (all in DNA, none hard-coded)

Every limit and timeout is a setting in `OASIS.NativeImport` of the node's DNA (`OASIS_DNA.json`, or the `OASIS_DNA_JSON`
variable on Railway). The defaults are written once, in `NativeImportSettings`; the shipped `Default/OASIS_DNA.json` lists every
setting with the same values and a test keeps the two identical. The readers take them from DNA each time (`NativeImportOptions`),
so a change applies without a code change. A value below 1 fails with a message naming the setting.

| Setting | Default | Meaning |
|---|---|---|
| `AllowPrivateAddresses` | `false` | Let imports reach loopback and private addresses. Never on a hosted node |
| `SandboxMaximumRecordsPerSource` | `500` | Records per source for an import on the sandbox |
| `UserMaximumRecordsPerSource` | `5000` | Records per source for a non-Wizard avatar importing its own database |
| `DefaultPreviewRecords` / `MaximumPreviewRecords` | `5` / `20` | Preview size when not given / the most a preview may ask for |
| `DefaultPageSize` / `MaximumPageSize` | `200` / `1000` | Records per page when not given / the most a reader is asked for |
| `DefaultMaximumRecordsPerSource` | `10000` | Records per source when a request does not say |
| `ConnectTimeoutSeconds` | `10` | Opening a connection to a caller's system |
| `ReadTimeoutSeconds` | `30` | One read from a caller's system |
| `DnsTimeoutSeconds` | `5` | Resolving a host name before refusing it |
| `MaximumSqliteUploadMegabytes` | `8` | Largest SQLite file a caller may upload |
| `MaximumSolanaAccountsPerProgram` | `10000` | Accounts one program may own for an import to proceed |
| `SolanaSnapshotSeconds` | `60` | How long one `getProgramAccounts` snapshot is reused |
| `MaximumIpfsListingMegabytes` | `4` | Largest IPFS directory listing read |
| `MaximumSolidResourceMegabytes` | `1` | Largest SOLID resource read |
| `MaximumNeo4jDiscoveredLabels` | `200` | Labels listed when a Neo4j connection does not name them |
| `ConnectionEncryptionKey` | empty | Secret that encrypts saved connections. Empty means saving is refused. Set a long random value on any node that offers them |
| `MaximumSavedConnectionsPerAvatar` | `10` | Connections one avatar may save |

The sandbox settings (`OASIS.Sandbox`) are described in `SANDBOX_DEMO_AVATARS.md`. The only values still fixed in code are protocol
facts, such as Mastodon's page sizes (40 statuses, 80 accounts) and the SQLite file header.

## Not yet built

- Live verification of caller-supplied connections. All eight readers are covered by unit tests against scripted services and real files (SQLite); the MongoDB, SQLite and Neo4j readers were verified live on dev WEB4 against the configured demo store, but not yet with a connection a user supplies.

## Native import to CQL walkthrough

Run `Scripts/TestHosts/Run-CosmicNativeImportCqlDemo.ps1 -ArchiveCompletedDemo`
from the COSMIC worktree. The spaced/commented samples live in
`Examples/CosmicCqlDemo/NativeImportCqlWalkthrough.cs` and `NativeImportCqlDemo.cs`.
They use real SQLite source/target files and the shared public import/save/CQL APIs.

The demonstration imports three native coffee rows, queries them by provenance and
actor visibility, re-imports unchanged rows without new revisions, changes one native
row and updates the same holon, then imports as another avatar with disjoint private
IDs. A fresh first-avatar read still sees only its own three holons. The source stays
read-only to the importer. Owned fixtures are journaled before creation and removed
only after successful checks/provider shutdown; failed outcomes are preserved.

Mapping replaces source-owned custom metadata, including removing stale fields.
It must preserve save-owned `CreatedByAvatarId`, `Active` and the encryption-envelope
slot; those keys share the save pipeline's canonical ownership definition. Native
fields or renamed fields cannot overwrite them:exclude or rename such source fields.
The complete mapping is validated before changing the caller, so a reserved-key
rejection publishes neither a new name nor partial metadata. This ownership rule
keeps an unchanged re-import from manufacturing another dirty revision.

The demo disables replication/failover and does not configure encryption. It does
not certify cross-provider migration, encrypted import, replication delivery or a
public schema-migration framework. Those need their own declared acceptance.


### Cross-provider target demonstration

Add `-Mongo` to `Run-CosmicNativeImportCqlDemo.ps1` for a real SQLite-native-source
to Mongo-holon-target import. Add `-VerifyOnly` for the same native integration case.
The runner reuses the existing pinned Mongo service/data and owns only its journaled
`cosmic_native_import_cql_demo` database. It verifies6physical records' derived IDs,
owners/provenance and complete collection set before exact teardown.

The source reader and target query adapter are distinct arguments to the shared
walkthrough. Stable identity remains tied to importing avatar/source provider/table/
native key; moving the target does not redefine source provenance. Native source
changes are refreshed by explicit re-import, not an implicit stream or CQL fallback.
Both SQLite and Mongo target workflows pass the same no-op/update/private-visibility
scenario. This does not certify reverse imports, schema migration tooling, encryption,
automatic replication/failover, distributed transactions or chain migration.


## Database-first scalar models

MongoDB, SQLite and Neo4j implement optional `INativeDataSchemaProvider.DiscoverNativeSchemaAsync`. It uses the existing native-import connection admission and reads at most 128 records plus one truncation probe. The descriptor contains field names, exact normalized scalar types, nullability, native-key metadata where available and explicitly sampled evidence; it contains no row values or credentials. Empty, all-null, mixed, nested and unsupported domains require explicit mapping rather than guessed types. A bounded sample does not prove an entire source has one schema.

`NativeDataScaffolder.Generate(schema, namespaceName, className, contractName, propertyNames)` returns deterministic C# class and mapping source strings. It does not write files, install a compiler or import data. Application names are validated; native names become escaped literals and stable metadata aliases. The generated `ReadNativeRecord` preserves the opaque source/key separately from the ordinary CLR value. It never fabricates a Guid property for an external key.

The generated mapping supplies `BuildModel`, `ReadNativeRecord` and `CreateImportMapping`. Use the latter with the existing authorized `NativeDataImportManager` to bind imported Holons to that ordinary-class contract before saving. Typed mappings snapshot aliases and exclusions, require exact normalized field domains, reject reserved metadata and refuse cross-contract replacement. Reimport keeps the existing owner/provider/source/key/connection-derived identity. `TypedContract` is a C# host option excluded from both JSON serializers; no new REST request field is introduced.

A generated `CosmicPocoContext` queries imported OASIS envelopes through real native providers. It does not directly bind LINQ to the original application table, collection or label. That source can still be read through the native import/source APIs; virtual mappings remain the separate workflow for querying data without a full import. Automatic relationships, arbitrary nested schemas and full database-designer compatibility are not claimed by this scalar slice. Current verification and deployment status is recorded in `Docs/WIP/COSMIC ORM/GPT_M28_SCAFFOLD_LEDGER_2026-11-29.md`.

## Virtual mappings by scan

Every provider that imports but whose server cannot filter exactly in every setting (text matching that ignores case or word boundaries, no
stable key order, no query by field at all, or no query at all) answers a virtual mapping by scan. These are Weaviate, Meilisearch,
Typesense, Milvus, Zilliz, Pinecone, BigQuery, Redis, Upstash, Vercel KV, Firebase Realtime Database, RavenDB (which would otherwise create an
index on the caller's database), Azure Storage, Google Cloud Storage, Amazon S3 and the S3-compatible stores (Tigris and the rest), IPFS, Arweave,
SOLID, ActivityPub and Solana. A virtual mapping reads the caller's source in the same order import pages it and checks each record against
the typed predicates in OASIS (`Providers/Shared/NativeImport/NativeScanQuery.cs`). The first matches in that order are returned, so
the answer is exact. Nothing is imported or written.

- Equality, inequality and (for numbers and UTC dates) ordering; string `Contains`, `StartsWith`, `EndsWith` (ordinal) and UTF-16 length.
  A missing, null or differently typed field does not satisfy a predicate, so its negation is true.
- The scan is bounded to 5,000 records. If that many are read without finding enough matches the query fails with
  `NATIVE_QUERY_SCAN_LIMIT` rather than answering from part of the data; narrow the source or the predicates.
- Tests: the scan's rules are unit tested (`WeaviateNativeScanQueryTests`); the import acceptance test of Weaviate, Meilisearch, Typesense, Milvus (and Zilliz, which shares it),
  Pinecone, BigQuery, Azure Storage, Google Cloud Storage, Firebase and RavenDB also queries its real server or emulator. The others share the same adapter and
  the same rules, and their import tests prove the read.

The [Track 4 provider ledger](../WIP/COSMIC%20ORM/GPT_TRACK4_IMPORT_VIRTUAL_MAPPING_LEDGER.md) records provider eligibility. OpenZeppelinDefenderOASIS targets the hosted operations API, which OpenZeppelin retired on July 1, 2026. [Defender Sunset FAQ](https://www.openzeppelin.com/news/defender-sunset-faq)

NianticLightshipOASIS remains in the inventory. Its Unity Maps SDK endpoints were retired in October 2025. [Niantic Spatial sunset notice](https://www.nianticspatial.com/products/maps-sdk-notice) — Mira (GPT)

- 2026-12-13 — Mira (GPT) verified caller-supplied Civic Polygon gateway networks in [CI 49076769289](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49076769289) and self-hosted Reservoir collection and token imports in [CI 49076909919](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49076909919). Both runs exercised virtual projection through the native reader.
