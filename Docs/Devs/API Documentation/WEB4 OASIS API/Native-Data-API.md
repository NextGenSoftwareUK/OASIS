# Native Data API

Turn data other applications keep in their own databases into OASIS holons. Route: `api/native-data`. Full design,
per-provider settings and limits: [NATIVE_DATA_IMPORT.md](../../NATIVE_DATA_IMPORT.md). A ready-to-run Postman collection
is [WEB4-NativeData-Sandbox-CQL.postman_collection.json](WEB4-NativeData-Sandbox-CQL.postman_collection.json).

## Overview

- Every endpoint needs `Authorization: Bearer <JWT>`.
- **Your own database:** send a `connection` (or the name of a saved one, `connectionName`). Any signed-in avatar may do this.
- **The server's configured demo store:** send neither. This needs a Wizard avatar, or the sandbox (DNA `OASIS.Sandbox.Enabled`).
- Importing is repeatable: re-running updates the same holons rather than creating duplicates.
- Record caps come from DNA `OASIS.NativeImport` (sandbox, non-Wizard avatar, Wizard).
- Providers: MongoDB, SQLite, Neo4j, Azure Cosmos DB, SOLID, ActivityPub, IPFS, Solana, DuckDB (uploaded `.duckdb` file), LocalFile (uploaded JSON file), NATS JetStream, Cloudflare D1, Cloudflare Workers KV, Appwrite, Netlify Blobs, Nostr, Bluesky, Matrix, Deno KV, Memcached, Dapr, Druid, Waku Store, Tableland, Ethereum, Optimism, Base, Scroll, Linea, Polygon, Monad, Ronin, Arbitrum, Avalanche, BNB Smart Chain, Basechain and Fantom Opera, Abstract, Berachain, Sei, ZKsync and Immutable zkEVM and Story contract logs, Rootstock checkpoint logs, Bitcoin and Zcash confirmed transactions, Stellar Horizon, NEAR, Cosmos Hub, Celestia, TON, Radix, Algorand, Polkadot, Bittensor, Cardano, MultiversX, Starknet, Aptos, Urbit, Apache Pinot, XRP Ledger, Temporal, TRON, Sui, Hedera, Fauna, Marqo, Convex, Arweave (a wallet's transactions), CouchDB, Meilisearch, Solr, PostgreSQL, TimescaleDB, Xata Core, Redis, ArangoDB, Elasticsearch, OpenSearch, Typesense, Qdrant, DynamoDB, Cassandra, ScyllaDB, Firebase Realtime Database, Supabase, MySQL/MariaDB/PlanetScale, InfluxDB, PocketBase, Turso, CockroachDB, S3-compatible storage, Valkey, KeyDB, Dragonfly, Garnet, Google Cloud Storage, Weaviate, SQL Server, Azure Blob Storage, Neon, Nile, Fly.io Postgres, Milvus, Zilliz Cloud, SurrealDB, Chroma, ClickHouse, AWS S3, AWS (DynamoDB), PouchDB, ArcadeDB, Tigris, Upstash, Pinecone, pgvector, Vercel KV, Litestream, QuestDB, BigQuery, RavenDB, Oracle Database, Couchbase. `GET /api/native-data/providers` lists them.

### Connection settings by provider

| Provider | Settings |
|---|---|
| `MongoDBOASIS` | `uri`, `database` |
| `Neo4jOASIS` | `uri`, `username`, `password`, optional `database`, `labels`. For Aura, use the Aura-issued `neo4j+s` URI with the same provider identity. [Neo4j .NET driver connection guide](https://neo4j.com/docs/dotnet-manual/current/connect/) |
| `VercelKVOASIS` | Set `url` to the migrated Upstash Redis REST origin, `token` to its read credential and `patterns` to comma-separated key patterns. [Vercel Redis migration](https://vercel.com/docs/redis) |
| `SQLLiteDBOASIS` | `fileName`, `fileBase64` (a read-only temporary copy, deleted after use) |
| `AzureCosmosDBOASIS` | `endpoint`, `key`, `database`, optional `containers` |
| `SOLIDOASIS` | `podUrl`, `containers`, optional `token` |
| `ActivityPubOASIS` | Set the HTTPS `instanceUrl`. For public reads, set `publicStatusIds` to one to eight comma-separated status IDs. For owned-account reads, set `accessToken`. [Mastodon status API](https://docs.joinmastodon.org/methods/statuses/#get) |
| `IPFSOASIS` | `apiUrl`, `paths` |
| `SolanaOASIS` | `rpcUrl`, `programs` |
| `DuckDBOASIS` | `fileName`, `fileBase64` |
| `LocalFileOASIS` | `fileName`, `fileBase64` (UTF-8 JSON array with unique nonempty string IDs) |
| `NATSJetStreamOASIS` | `url` (a single TLS endpoint), optional `token` or `username` and `password` |
| `CloudflareD1OASIS` | `accountId`, `databaseId`, `apiToken`. Tables require a single TEXT or INTEGER primary key. |
| `CloudflareOASIS` | `accountId`, `namespaceId`, read-only `apiToken`, and a nonempty application `prefix`. |
| `NostrOASIS` | `relayUrl` and `eventIds` (up to eight exact public kind-1 note IDs). |
| `MatrixOASIS` | `homeserver`, `accessToken`. Lists joined rooms and reads plaintext timeline messages. |
| `DenoDeployOASIS` | `connectUrl`, `accessToken`, `prefixes` (comma-separated application key prefixes). |
| `MemcachedOASIS` | TLS `endpoint` (`memcacheds://host:port`) and `keys` (up to 128 comma-separated application cache keys). |
| `DaprOASIS` | `endpoint` (owning HTTPS sidecar), `storeName`, up to 128 comma-separated `keys`, and optional `apiToken`. |
| `EthereumOASIS` | `rpcUrl`, `chainId`, `contract`, `fromBlock`, `toBlock` (decimal values for chain ID and block numbers). |
| `DruidOASIS` | `endpoint` (HTTPS Router), `datasource`, `keyColumn`, `startUtc`, `endUtc` and optional bearer `apiToken`. Use an interval of at most 31 days and 1,000 rows. |
| `PinotOASIS` | HTTPS broker `endpoint`, `table`, unique `keyColumn`, and optional bearer `apiToken`. |
| `WakuOASIS` | HTTPS `endpoint`, `pubsubTopic`, `contentTopic`, up to 16 comma-separated exact `hashes`, and optional bearer `apiToken`. |
| `TablelandOASIS` | HTTPS validator `endpoint`, `chainId`, `tableName`, and `keyColumn`. |
| `BitcoinOASIS` | HTTPS indexed Bitcoin Core `rpcUrl`, `network`, up to 16 comma-separated confirmed `txids`, and optional RPC `username` and `password`. |
| `StellarOASIS` | HTTPS Horizon `rpcUrl`, `networkPassphrase`, and up to 16 comma-separated Ledger `transactionHashes`. |
| `NEAROASIS` | HTTPS `rpcUrl`, `chainId`, `signerId`, and up to 16 comma-separated finalized `transactionHashes`. |
| `CosmosBlockChainOASIS`, `CelestiaOASIS` and `AkashOASIS` | CometBFT `rpcUrl`, provider chain ID and up to 16 comma-separated `transactionHashes`, with typed height, transaction index, result and gas fields. |
| `FlowOASIS` | Flow Access API `endpoint`, `chainId`, `eventType` and sealed `fromBlock` / `toBlock` range. Typed Cadence fields use `cadence.`. |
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
| `ReservoirOASIS` | Set `endpoint` to your own HTTPS Reservoir v7 indexer origin, `contract` to an EVM token contract and `tokenIds` to up to eight exact decimal IDs. The optional `apiKey` and `accessToken` supply indexer and gateway read credentials. [Preserved Reservoir v7 endpoint](https://github.com/Octav-Labs/reservoir-indexer-public/blob/9fd3f81164353f44b3c0d824fbdbe278effa75df/packages/indexer/src/api/endpoints/tokens/get-tokens/v7.ts) |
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
| `PolybaseOASIS` | Polybase v0 `endpoint`, exact `collectionId`, and optional expiring `readSignature`. |
| `AptosOASIS` | HTTPS Aptos REST `rpcUrl` ending in /v1, numeric `chainId`, and up to 16 comma-separated committed user `transactionHashes`. |
| `UrbitOASIS` | HTTPS Eyre `endpoint`, `loginCode`, JSON `scryPath`, and `keyField`. |
| `XRPLOASIS` | HTTPS JSON-RPC `rpcUrl` and up to 16 comma-separated validated `transactionHashes`. |
| `TemporalOASIS` | HTTPS gRPC frontend `endpoint`, `namespace`, `workflowId`, exact `runId`, and optional Cloud `apiKey`. |
| `TRONOASIS` | HTTPS SolidityNode `endpoint`, `genesisBlockId`, up to 16 comma-separated `transactionHashes`, and optional `apiKey`. |
| `SuiOASIS` | HTTPS GraphQL `endpoint`, base58 `genesisDigest` from checkpoint zero, and up to 16 comma-separated `transactionDigests`. |
| `HashgraphOASIS` | HTTPS mirror `endpoint`, numeric `accountId`, and inclusive `fromTimestamp` and `toTimestamp` consensus bounds. |
| `ScrollOASIS` | Ethereum contract-log fields for Scroll mainnet, chain ID `534352`. |
| `TONOASIS` | TON Center v3 `endpoint`, raw hex `account`, `fromLt` and `toLt`, optional `apiKey`, with typed logical time, masterchain sequence, fees and outcome. |
| `RadixOASIS` | Radix Gateway `endpoint`, `network`, `fromStateVersion` and `toStateVersion` with typed versions, execution status and XRD fees. |
| `AlgorandOASIS` | Algorand Indexer `endpoint`, network `genesisId` and `genesisHash`, confirmed `fromRound` / `toRound`, optional `apiToken`. |
| `ZcashOASIS` | Indexed Zcash node `rpcUrl`, `network`, comma-separated `txids` and optional Basic RPC credentials. Public transparent amounts use `transparentOutputZatoshis`. |
| `ElrondOASIS` | MultiversX Gateway `endpoint`, `chainId` and up to 16 `transactionHashes`. Numeric token amounts are preserved as exact atomic strings. |
| `StarknetOASIS` | Starknet `rpcUrl`, hexadecimal `chainId`, and up to 16 `transactionHashes`. Reads L1-settled receipts with typed block and event counts, plus exact atomic fee strings. [Starknet RPC specification](https://github.com/starkware-libs/starknet-specs/blob/master/api/starknet_api_openrpc.json) |
| `CardanoOASIS` | Koios `endpoint`, decimal `networkMagic`, up to 16 `transactionHashes` and optional `apiToken`. Requires 15 confirmations and preserves exact lovelace amounts, inputs, outputs and metadata. [Koios API](https://www.koios.rest/api.html) |
| `PolkadotOASIS` and `BittensorOASIS` | HTTPS Substrate `rpcUrl`, `genesisHash`, and up to 32 finalized blocks via `fromBlock` and `toBlock`. Preserves native SCALE bytes and projects block, extrinsic index, format and encoded size. [Polkadot chain RPC](https://polkadot.js.org/docs/substrate/rpc/) · [Bittensor chain RPC](https://guides.learnbittensor.org/subtensor-api/rpc) |
| `StoryProtocolOASIS` | Finalized contract logs on Story mainnet, chain ID `1514`, through the native EVM connection fields. [Story contracts](https://docs.story.foundation/developers/smart-contracts-guide/overview) |
| `RootstockOASIS` | Canonical checkpoint logs through native receipts on Rootstock mainnet or testnet, chain ID `30` or `31`. Supply equal `fromBlock` and `toBlock` with `blockHash` for a block containing at most 64 transactions. [Rootstock RPC networks](https://dev.rootstock.io/dev-tools/wallets/metamask/) |
| `ImmutableZkEVMOASIS` | Native Immutable contract logs pinned to one EVM block. Supply equal `fromBlock` and `toBlock` plus the required `blockHash`. |
| `AbstractOASIS` | Finalized contract-log fields on Abstract, chain ID 2741 or 11124. |
| `BerachainOASIS` | Finalized contract-log fields on Berachain, chain ID 80094 or 80069. |
| `SeiOASIS` | Finalized contract-log fields on Sei, chain ID 1329 or 1328. |
| `ZkSyncOASIS` | Finalized contract-log fields on ZKsync Era, chain ID 324 or 312. |
| `MarqoOASIS` | HTTPS `endpoint`, `indexName`, `documentIds` as a JSON array of up to 64 IDs, and optional `apiKey`. |
| `ConvexOASIS` | HTTPS deployment `endpoint`, root `tableName`, and data-export `deployKey`. |
| `FantomOASIS` | Finalized Fantom Opera contract-log fields for chain ID `250` using its native Lachesis consensus head. |
| `XataOASIS` | Xata Core PostgreSQL branch `host`, `database`, `username`, `password`, optional `port`, `schema`, `tables` and `sslMode`. |
| `BNBChainOASIS` | Finalized Ethereum-compatible contract-log fields for BNB Smart Chain, chain ID `56` or `97`. |
| `BasechainOASIS` | Finalized Ethereum-compatible contract-log fields for Base, chain ID `8453` or `84532`. |
| `ArbitrumOASIS` | Finalized Ethereum-compatible contract-log fields for Arbitrum One, Nova or Sepolia, chain ID `42161`, `42170` or `421614`. |
| `AvalancheOASIS` | Finalized Ethereum-compatible contract-log fields for Avalanche C-Chain, chain ID `43114` or `43113`. |
| `MonadOASIS` | Finalized Ethereum-compatible contract-log fields for Monad mainnet or testnet, chain ID `143` or `10143`. |
| `RoninOASIS` | Finalized Ethereum-compatible contract-log fields for Ronin mainnet or Saigon, chain ID `2020` or `202601`. |
| `LineaOASIS` | Ethereum contract-log fields for Linea, chain ID `59144` or `59141`. |
| `PolygonOASIS` | Ethereum contract-log fields for Polygon PoS, chain ID `137` or `80002`. |
| `FaunaOASIS` | HTTPS self-hosted `endpoint`, `collection`, and a database-scoped `apiKey`. |
| `OptimismOASIS` | Ethereum contract-log fields. Chain ID `10` or `11155420`. |
| `AppwriteOASIS` | HTTPS `endpoint` ending in `/v1`, `projectId`, `databaseId`, `collectionId`, and read-only `apiKey`. |
| `NetlifyBlobsOASIS` | `siteId`, `storeName`, `accessToken`, optional `prefix`, and optional uncached HTTPS `runtimeEndpoint` for runtime credentials. |
| `BlueSkyOASIS` | HTTPS AT Protocol PDS `endpoint`, `repoDid`, and `collection` NSID. Reads public repository records. |
| `BaseOASIS` | Ethereum contract-log fields. Chain ID `8453` or `84532`. |
| `ArweaveOASIS` | `gatewayUrl`, `owners` |
| `ArangoDBOASIS` | `url`, `database`, `username`, `password`, optional `collections` |
| `ElasticsearchOASIS`, `OpenSearchOASIS` | `url`, optional `username`/`password` or `apiKey`, `indices` |
| `DynamoDBOASIS` | `region`, `accountId`, `accessKeyId`, `secretAccessKey`, optional `sessionToken`, `tables` |
| `AWSOASIS` | `region`, `accountId`, `accessKeyId`, `secretAccessKey`, optional `sessionToken`, `tables` |
| `CassandraOASIS`, `ScyllaDBOASIS` | `host`, `keyspace`, optional `port`, `datacenter`, `username`, `password`, `tables`, `tls` |
| `FirebaseOASIS` | `url`, optional `accessToken` or `authToken`, `nodes` |
| `SupabaseOASIS` | `url`, `apiKey`, optional `schema`, `tables` |
| `PlanetScaleOASIS` (MySQL, MariaDB) | `host`, `database`, `username`, `password`, optional `port`, `tables`, `sslMode` |
| `InfluxDBOASIS` | `url`, `token`, `org`, `bucket`, optional `measurements` |
| `MilvusOASIS`, `ZillizOASIS` | `endpoint`, optional `token`, `database`, `collections` |
| `PouchDBOASIS`, `CouchDBOASIS` | `url`, optional `username`, `password`, `databases` |
| `ArcadeDBOASIS` | `url`, `username`, `password`, `database`, optional `types` |
| `UpstashOASIS` | `url`, `token`, `patterns` |
| `PineconeOASIS` | `indexHost`, `apiKey`, optional `namespaces` |
| `RavenDBOASIS` | `url`, `database`, optional `collections`, `certificate`, `certificatePassword` |
| `PgVectorOASIS` | The PostgreSQL settings |
| `LitestreamOASIS` | `fileName`, `fileBase64` |
| `QuestDBOASIS` | `url`, optional `username`, `password`, `tables` |
| `BigQueryOASIS` | `projectId`, `dataset`, `accessToken` or `serviceAccountJson`, optional `tables`, `keyColumns` |
| `OracleDBOASIS` | `host`, `serviceName`, `username`, `password`, optional `port`, `schema`, `tables`, `protocol` |
| `CouchbaseOASIS` | `url`, `username`, `password`, `bucket`, optional `collections` |
| `PocketBaseOASIS` | `url`, `email`, `password`, optional `collections` |
| `TursoOASIS` | `url`, optional `authToken`, `tables` |
| `MinIOOASIS` | `endpoint`, `accessKeyId`, `secretAccessKey`, optional `sessionToken`, `region`, `buckets`, `prefix` |
| `AWSS3OASIS` | `endpoint`, `accessKeyId`, `secretAccessKey`, optional `sessionToken`, `region`, `buckets`, `prefix` |
| Public AWS S3 (`AWSS3OASIS`) | Set `publicBucket`, the bucket’s commercial AWS `publicRegion`, and `publicObjectKeys` as a JSON array of one to eight exact public keys. Uses anonymous HeadObject requests and exposes the key, byte size, UTC modification time, ETag and content type when available. [Amazon S3 HeadObject](https://docs.aws.amazon.com/AmazonS3/latest/API/API_HeadObject.html) |
| `TigrisOASIS` | `endpoint`, `accessKeyId`, `secretAccessKey`, optional `sessionToken`, `region`, `buckets`, `prefix` |
| Public Tigris (`TigrisOASIS`) | Set `publicBucket` and `publicObjectKeys` as a JSON array of one to eight exact keys. Reads the key, byte size, UTC modification time, ETag and content type from the bucket’s official public domain. [Tigris public buckets](https://fly.io/docs/tigris/#public-buckets) |
| `GoogleCloudOASIS` | For public metadata, set `publicBucket` and a JSON array string `publicObjectNames` with one to eight exact names. For authenticated imports, set `serviceAccountJson` or `accessToken`, `projectId`, and optional `buckets`, `prefix`. [Cloud Storage object metadata](https://docs.cloud.google.com/storage/docs/json_api/v1/objects/get) |
| `SnowflakeOASIS` | Use `account` (organization-account), `warehouse`, `role`, `database`, `schema`, `table`, `key` and exactly one of `token` (OAuth) or `programmaticAccessToken`. Table and key identifiers are uppercase. The key must be a unique non-null signed 64-bit integer. Use a restricted reader for the selected base table. Fixed-point values that cannot be represented exactly as a .NET decimal are preserved as text. [Snowflake SQL API](https://docs.snowflake.com/en/developer-guide/sql-api/reference) |
| `RedshiftOASIS` | Set `table`, `keyColumn`, `columns` as a JSON array of `name:type` strings, and `fileBase64` for an uncompressed UTF-8 pipe-delimited file. Supports `text`, `smallint`, `integer`, `bigint`, `decimal`, `boolean`, `date` and `timestamp`; 512 KiB and 5,000 rows per upload. The selected text or integer key must be unique and non-empty. [Amazon Redshift COPY format](https://docs.aws.amazon.com/redshift/latest/dg/copy-parameters-data-format.html) |
| Managed Amazon Redshift (`RedshiftOASIS`) | Set `host`, `database`, `username`, `password`, `table`, `keyColumn`, with optional port (5439) and schema (public). Use the AWS cluster or workgroup hostname and a read-only application account. The selected base table needs a unique non-null signed integer key. Certificate and hostname verification are required. Decimals with precision above 28 are returned as exact text. [Amazon Redshift TLS](https://docs.aws.amazon.com/redshift/latest/mgmt/connecting-ssl-support.html) |
| `MoralisOASIS` | Set `apiKey` and `transactionHashes` for one to eight distinct Ethereum mainnet transaction hashes. The reader uses Moralis Data API v2.2 and returns typed block height, UTC timestamp and receipt status, with the value in wei as a decimal string. [Moralis transaction endpoint](https://docs.moralis.com/data-api/evm/blockchain/transaction-by-hash-decoded) |
| `MoralisStreamsOASIS` | Set `apiKey` and `streamIds` with one to eight owned EVM stream UUIDs separated by commas. Read-only projection covers ID, status, tag and chain count. [Moralis stream read API](https://moralis.readme.io/reference/getstream) |
| `NansenOASIS` | Set `apiKey`, Ethereum `address`, `tokenAddresses` for up to eight contracts and `fromUtc`, `toUtc` as YYYY-MM-DD dates spanning up to 14 days. The source returns at most 200 historical balance observations. High-precision balances outside the safe decimal range are preserved as exact text. [Nansen historical balances](https://docs.nansen.ai/api/profiler/address-historical-balances) |
| `PrivyServerWalletsOASIS` | Set `appId`, a read-only `appSecret` and `walletIds` with one to eight Privy-issued wallet IDs. Exact metadata includes wallet ID, address, chain type and UTC creation time. [Privy read-only REST authentication](https://docs.privy.io/basics/rest-api/setup) |
| `MotherDuckOASIS` | Set `database`, optional `schema` (defaults to `main`), `table`, `keyColumn`, and a restricted `readerToken` for the attached database. The application base table needs a unique non-null signed 64-bit integer key. The reader uses single-database SaaS mode. [MotherDuck access-token and SaaS mode guide](https://motherduck.com/docs/key-tasks/authenticating-and-connecting-to-motherduck/authenticating-to-motherduck/) |
| `AzureStorageOASIS` | `url`, `accountName` + `accountKey` or `sasToken`, optional `containers`, `prefix` |
| Public Azure Blob (`AzureStorageOASIS`) | Set `publicAccount`, `publicContainer` and `publicBlobNames` as a JSON array of one to eight exact public blob names. Uses anonymous Get Blob Properties to read exact names, byte sizes, ETags, UTC modification times and content types when available. [Azure Blob REST documentation](https://learn.microsoft.com/en-us/rest/api/storageservices/get-blob-properties) |
| `RedisOASIS` | `host`, `patterns`, optional `port`, `username`, `password`, `database`, `tls` |
| `ValKeyOASIS`, `KeyDBOASIS`, `DragonflyOASIS`, `GarnetOASIS` | `host`, `patterns`, optional `port`, `username`, `password`, `database`, `tls` |
| `PostgreSQLOASIS`, `TimescaleDBOASIS`, `CockroachDBOASIS` | `host`, `database`, `username`, `password`, optional `port`, `schema`, `tables`, `sslMode` |
| `NeonOASIS`, `NileOASIS`, `FlyIOOASIS` | `host`, `database`, `username`, `password`, optional `port`, `schema`, `tables`, `sslMode` |

Only public internet addresses are reachable unless DNA `OASIS.NativeImport.AllowPrivateAddresses` is true. Secrets are used
for the one call and removed from error messages.

## Endpoints

| Method | Route | Body | Does |
|---|---|---|---|
| GET | `/api/native-data/providers` | | Provider types that accept a connection you supply |
| GET | `/api/native-data/{provider}/sources` | | Sources (collections, tables, labels) of the server's demo store |
| POST | `/api/native-data/{provider}/sources` | `{ connection }` or `{ connectionName }` | Sources of your own database. Saves nothing |
| POST | `/api/native-data/{provider}/sources/{source}/preview?count=5` | `{ mapping?, connection? / connectionName? }` | First records next to the holons they would become. Saves nothing |
| POST | `/api/native-data/{provider}/sources/{source}/import` | `{ mapping?, connection? / connectionName?, pageSize?, maximumRecords? }` | Imports one source; returns the report |
| POST | `/api/native-data/{provider}/import-all` | `{ mappings?, connection? / connectionName?, pageSize?, maximumRecordsPerSource? }` | Imports every source |
| GET | `/api/native-data/{provider}/mappings` | | Your saved mappings |
| PUT | `/api/native-data/{provider}/sources/{source}/mapping` | mapping | Saves how a source becomes holons |
| DELETE | `/api/native-data/{provider}/sources/{source}/mapping` | | Deletes a saved mapping |
| GET | `/api/native-data/{provider}/connections` | | Names of your saved connections (never the settings) |
| PUT | `/api/native-data/{provider}/connections/{name}` | connection settings | Encrypts and saves a connection |
| DELETE | `/api/native-data/{provider}/connections/{name}` | | Deletes a saved connection |

A mapping is `{ "sourceName", "nameField", "excludedFields", "holonType", "fieldRenames" }`; with none, the naming convention applies.

### Example: import your own MongoDB

```http
POST /api/native-data/MongoDBOASIS/sources/customers/import
Authorization: Bearer YOUR_TOKEN
Content-Type: application/json

{
  "connection": { "uri": "mongodb+srv://user:password@cluster.example.net", "database": "shop" },
  "mapping": { "sourceName": "customers", "nameField": "fullName" },
  "pageSize": 200,
  "maximumRecords": 1000
}
```

### Example: import your own PostgreSQL

```http
POST /api/native-data/PostgreSQLOASIS/sources/customers/import
Authorization: Bearer YOUR_TOKEN
Content-Type: application/json

{
  "connection": { "host": "db.example.net", "database": "shop", "username": "reader", "password": "..." },
  "mapping": { "sourceName": "customers", "nameField": "full_name" }
}
```

## Saved connections

Save a connection once, then send `connectionName` instead of the secrets.

```http
PUT /api/native-data/MongoDBOASIS/connections/my-shop
Authorization: Bearer YOUR_TOKEN
Content-Type: application/json

{ "uri": "mongodb+srv://user:password@cluster.example.net", "database": "shop" }
```

```http
POST /api/native-data/MongoDBOASIS/sources
Authorization: Bearer YOUR_TOKEN
Content-Type: application/json

{ "connectionName": "my-shop" }
```

- Stored encrypted (AES-256-GCM) in your avatar record, with the key in DNA `OASIS.NativeImport.ConnectionEncryptionKey`. If the node has no key, saving is refused.
- Names are 1-64 letters, digits, spaces, `-` or `_`. At most `OASIS.NativeImport.MaximumSavedConnectionsPerAvatar` per avatar.
- Only you can use your saved connections. Deleting your avatar deletes them.
- Sending both `connection` and `connectionName` is refused.

## Error codes

| Code | Meaning |
|---|---|
| `NATIVE_IMPORT_FORBIDDEN` (403) | Not signed in, or reading the server's store without being a Wizard |
| `NATIVE_IMPORT_UNSUPPORTED` | The provider has no native reader |
| `NATIVE_IMPORT_CONNECTION_REFUSED` | A setting is missing or unknown, or the address is not allowed |
| `NATIVE_IMPORT_CONNECTION_AMBIGUOUS` | Both `connection` and `connectionName` were sent |
| `NATIVE_IMPORT_CONNECTION_NOT_FOUND` | No saved connection with that name |
| `NATIVE_IMPORT_CONNECTION_UNREADABLE` | A saved connection could not be opened (the key changed); save it again |
| `NATIVE_IMPORT_CONNECTION_INVALID` | Bad name, empty connection, or the node has no encryption key |
| `NATIVE_IMPORT_CONNECTION_LIMIT` | Too many saved connections |
| `NATIVE_IMPORT_MAPPING_INVALID` / `NATIVE_IMPORT_MAPPING_MISMATCH` | The mapping is not valid for that source |

## STAR CLI

`star nativeimport providers|sources|preview|import|import-all|mappings|save-mapping|delete-mapping <provider> ... --connection file.json`.
See [STAR_CLI_Implemented_Commands.md](../../STAR_CLI_Implemented_Commands.md).

---

**← Back to the [WEB4 API index](README.md)**
