#!/usr/bin/env python3
"""Generate the WEB4 Native Data / Sandbox / CQL Postman collection without embedding any credentials.

Run: py -3 Scripts/generate_native_data_postman.py
"""
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
TARGET = ROOT / "Docs/Devs/API Documentation/WEB4 OASIS API/WEB4-NativeData-Sandbox-CQL.postman_collection.json"

MONGO_CONNECTION = {"uri": "{{mongoUri}}", "database": "{{mongoDatabase}}"}
MAPPING = {"sourceName": "{{sourceName}}", "nameField": "Name", "excludedFields": ["internalNotes"]}


def item(name, method, path, body=None, description=None, tests=None, headers=None, bearer=True):
    header = [{"key": "Content-Type", "value": "application/json"}] + (headers or [])
    if bearer:
        header.append({"key": "Authorization", "value": "Bearer {{bearerToken}}"})
    request = {"method": method, "header": header, "url": "{{web4BaseUrl}}" + path}
    if description:
        request["description"] = description
    if body is not None:
        request["body"] = {"mode": "raw", "raw": json.dumps(body, indent=2), "options": {"raw": {"language": "json"}}}
    result = {"name": name, "request": request}
    if tests:
        result["event"] = [{"listen": "test", "script": {"type": "text/javascript", "exec": tests}}]
    return result


def folder(name, items, description=None):
    result = {"name": name, "item": items}
    if description:
        result["description"] = description
    return result


def status_ok(label="OK"):
    return [f"pm.test('{label}', () => pm.expect(pm.response.code).to.be.oneOf([200, 201]));"]


def collection():
    sign_in = item("Sign in (stores bearerToken)", "POST", "/api/avatar/authenticate",
                   {"username": "{{username}}", "password": "{{password}}"}, bearer=False,
                   description="Sign in with your own avatar. Put username and password in your Postman environment, never in the collection.",
                   tests=["const body = pm.response.json();",
                          "const avatar = (body.result && body.result.result) || body.result || {};",
                          "if (avatar.jwtToken) pm.collectionVariables.set('bearerToken', avatar.jwtToken);",
                          "pm.test('Signed in', () => pm.expect(avatar.jwtToken).to.be.a('string'));"])

    sandbox = folder("Sandbox (only where DNA OASIS.Sandbox.Enabled is true; otherwise 404)", [
        item("Start a demo session (creates a throwaway avatar and signs it in)", "POST", "/api/sandbox/session", bearer=False,
             description="Creates a verified demo avatar named <prefix><8 hex> that is deleted with all its data after DNA OASIS.Sandbox.DemoAvatarRetentionMinutes. "
                         "Limited per address per hour and per day (HTTP 429).",
             tests=["const body = pm.response.json();",
                    "const avatar = body.result || {};",
                    "if (avatar.jwtToken) pm.collectionVariables.set('bearerToken', avatar.jwtToken);",
                    "pm.test('Demo session', () => pm.expect(pm.response.code).to.equal(200));"]),
        item("Delete your own demo avatar and its holons", "DELETE", "/api/sandbox/session"),
        item("Providers this avatar has taken offline", "GET", "/api/sandbox/faults"),
        item("Requests each offline provider has refused", "GET", "/api/sandbox/refusals"),
        item("Take a provider offline (5-120 seconds)", "POST", "/api/sandbox/providers/{{provider}}/offline?seconds=30",
             description="Only for your own requests; nobody else is affected."),
        item("Bring a provider back online", "POST", "/api/sandbox/providers/{{provider}}/online"),
        item("Write the demo shop into the sandbox native-apps databases", "POST", "/api/sandbox/native-demo",
             description="Idempotent. Writes customers, products and orders into the demo Mongo, SQLite and Neo4j stores so Native Data can import them."),
    ])

    native_get = [
        item("Providers that can import a connection you supply", "GET", "/api/native-data/providers", tests=status_ok()),
    ]
    demo = folder("Demo store (no connection: Wizard avatar, or the sandbox)", [
        item("Sources of the server's configured demo store", "GET", "/api/native-data/{{provider}}/sources"),
    ])
    own = folder("Your own database (send a connection)", [
        item("List sources", "POST", "/api/native-data/{{provider}}/sources", {"connection": MONGO_CONNECTION},
             description="Nothing is saved. MongoDB shown: uri + database. Other providers take their own settings (see Docs/Devs/NATIVE_DATA_IMPORT.md): "
                         "Neo4j uri/username/password, SQLite fileName/fileBase64, Cosmos endpoint/key/database, SOLID podUrl/containers, "
                         "ActivityPub instanceUrl with accessToken or publicStatusIds, IPFS apiUrl/paths, Solana rpcUrl/programs, DuckDB, LocalFile and Litestream fileName/fileBase64, "
                         "JetStream url/token, Cloudflare D1 accountId/databaseId/apiToken, Workers KV accountId/namespaceId/apiToken/prefix, Appwrite endpoint/projectId/databaseId/collectionId/apiKey, Netlify Blobs siteId/storeName/accessToken/prefix/runtimeEndpoint, Nostr relayUrl/eventIds, Bluesky endpoint/repoDid/collection, Matrix homeserver/accessToken, Deno KV connectUrl/accessToken/prefixes, Memcached endpoint/keys, Dapr endpoint/storeName/keys/apiToken, Druid endpoint/datasource/keyColumn/startUtc/endUtc/apiToken, Pinot endpoint/table/keyColumn/apiToken, Waku endpoint/pubsubTopic/contentTopic/hashes/apiToken, Tableland endpoint/chainId/tableName/keyColumn, Ethereum, Optimism, Base, Scroll, Linea, Polygon, Monad, Ronin, Arbitrum, Avalanche, BNB Smart Chain, Basechain and Fantom Opera, Abstract, Berachain, Sei and ZKsync Era rpcUrl/chainId/contract/fromBlock/toBlock, Story rpcUrl/chainId/contract/fromBlock/toBlock, Immutable zkEVM and Rootstock rpcUrl/chainId/contract/fromBlock/toBlock/blockHash, Bitcoin and Zcash rpcUrl/network/txids/username/password, Flow endpoint/chainId/eventType/fromBlock/toBlock, Decentraland endpoint/entityIds, Eclipse rpcUrl/genesisHash/signatures, EAS attestationUids, LayerZero V1 messageGuids, Hyperlane messageIds, deBridge orderIds, Synapse transactionIds, Stacks endpoint/transactionHashes/apiKey, Chainflip rpcUrl/genesisHash/fromBlock/toBlock, SignScan attestationIds, Filecoin rpcUrl/anchorHeight/messageCids/apiKey, LayerZero V2 messageGuids, GUN relayUrl/souls, Farcaster endpoint/fid/castHashes/apiKey, Blockscout endpoint/transactionHashes/apiKey, Wormhole emitterChain/emitterAddress/sequences, TON Center endpoint/account/fromLt/toLt/apiKey, Radix endpoint/network/fromStateVersion/toStateVersion, Algorand endpoint/genesisId/genesisHash/fromRound/toRound/apiToken, Starknet rpcUrl/chainId/transactionHashes, MultiversX endpoint/chainId/transactionHashes, Cardano endpoint/networkMagic/transactionHashes/apiToken, Polkadot and Bittensor rpcUrl/genesisHash/fromBlock/toBlock, Stellar Horizon rpcUrl/networkPassphrase/transactionHashes, NEAR rpcUrl/chainId/signerId/transactionHashes, Cosmos Hub, Celestia and Akash rpcUrl/chainId/transactionHashes, Aptos rpcUrl/chainId/transactionHashes, Sui endpoint/genesisDigest/transactionDigests, Urbit endpoint/loginCode/scryPath/keyField, XRP Ledger rpcUrl/transactionHashes, Temporal endpoint/namespace/workflowId/runId/apiKey, TRON endpoint/genesisBlockId/transactionHashes/apiKey, Hedera endpoint/accountId/fromTimestamp/toTimestamp, Fauna endpoint/collection/apiKey, Marqo endpoint/indexName/documentIds/apiKey, Convex endpoint/tableName/deployKey, Arweave gatewayUrl/owners, PostgreSQL or Xata Core host/database/username/password, Redis host/patterns/password, ArangoDB url/database/username/password, Chainlink rpcUrl/feed/roundIds, ENS rpcUrl/blockHeight/names, Vaulta and Telos endpoint/blockIds, Axelar rpcUrl/chainId/transactionHashes, Lens V3, Lens V2 and EigenLayer rpcUrl/chainId/contract/fromBlock/toBlock, Goldsky endpoint/entity/fields/entityIds, Algolia storyIds or applicationId/indexName/apiKey, Proof of Humanity addresses/ethereumBlock/gnosisBlock, Safe rpcUrl/chainId/contract/fromBlock/toBlock, Push Protocol channelAddresses, ENS off-chain names/apiKey, World ID v4 components, Sui zkLogin issuers, Polygon ID schemas, The Sandbox Polygon contracts, Chainlink Functions subscriptionIds, Biconomy chainIds, Cloudinary demo assets, Lit Chipotle addresses, Pimlico chainIds, ZeroDev Kernel contracts, XMTP backendUrl/addresses, Reservoir endpoint/contract/tokenIds/apiKey/accessToken, Miden heights, Espresso heights, Stargate messageGuids, Fhenix chainIds, Civic networkIds, Livepeer orchestratorAddresses, Aztec heights, Pinata cids, OrbitDB serviceUrl/serviceToken/address/prefix, Alchemy contractAddress/tokenIds/apiKey, Human Passport attestationUids, Connext events, Reclaim networks, Self attestationIds, zkPass transactionHashes, Holonym attestationIds, Scuttlebutt serviceUrl/serviceToken/feedId/keys, SubQuery heights, The Graph deployments, SEEDS settingKeys, Discord invites, Telegram channel/postIds, Fastly serviceUrl/serviceToken/keys, Ceramic serviceUrl/serviceToken/streamId/keys, Oracle Object Storage region/namespace/bucket/keys, ThreeFold nodeIds, Orion events, Cargo Gems rpcUrl/chainId/contract/fromBlock/toBlock, QuickNode Solana addresses, Gelato and Tenderly Ink heights, Ritual and Ankr Celo heights, GoldRush apiKey/transactionHashes, Dune apiKey/executionId, public Loom videoIds, WRLD buildingId/levelId/floorGeoJsonBase64, Mapbox, Google Maps embedded styles and HERE HARP styles via styleId/styleJsonBase64, Databricks SOURCE notebookId/language/sourceBase64, Privy public verification appId, Infura projectId/projectSecret/heights, ZKsync SSO rpcUrl/chainId/genesisHash/modules, Onion serviceUrl/serviceToken/encryptionKey/keys, approved Holochain app credentials and keys, Elasticsearch/OpenSearch url."),
        item("List the tables of your own Neon database", "POST", "/api/native-data/NeonOASIS/sources",
             {"connection": {"host": "{{pgHost}}", "database": "{{pgDatabase}}", "username": "{{pgUsername}}", "password": "{{pgPassword}}"}},
             description="NileOASIS and FlyIOOASIS take the same settings as PostgreSQL."),
        item("List the tables of your own PostgreSQL", "POST", "/api/native-data/PostgreSQLOASIS/sources",
             {"connection": {"host": "{{pgHost}}", "database": "{{pgDatabase}}", "username": "{{pgUsername}}", "password": "{{pgPassword}}"}},
             description="Optional settings: port, schema, tables, sslMode. Only tables with a primary key are offered."),
        item("List the tables of your own DynamoDB", "POST", "/api/native-data/DynamoDBOASIS/sources",
             {"connection": {"region": "{{awsRegion}}", "accountId": "{{awsAccountId}}", "accessKeyId": "{{awsAccessKeyId}}", "secretAccessKey": "{{awsSecretAccessKey}}"}},
             description="Optional settings: sessionToken, tables."),
        item("List the tables of your own Cassandra keyspace", "POST", "/api/native-data/CassandraOASIS/sources",
             {"connection": {"host": "{{cqlHost}}", "keyspace": "{{cqlKeyspace}}", "username": "{{cqlUsername}}", "password": "{{cqlPassword}}"}},
             description="ScyllaDBOASIS takes the same settings."),
        item("List the nodes of your own Firebase Realtime Database", "POST", "/api/native-data/FirebaseOASIS/sources",
             {"connection": {"url": "{{firebaseUrl}}", "accessToken": "{{firebaseAccessToken}}"}},
             description="Optional settings: authToken, nodes."),
        item("List the tables of your own Supabase project", "POST", "/api/native-data/SupabaseOASIS/sources",
             {"connection": {"url": "{{supabaseUrl}}", "apiKey": "{{supabaseApiKey}}"}},
             description="Optional settings: schema, tables."),
        item("List the tables of your own MySQL or MariaDB", "POST", "/api/native-data/PlanetScaleOASIS/sources",
             {"connection": {"host": "{{mysqlHost}}", "database": "{{mysqlDatabase}}", "username": "{{mysqlUsername}}", "password": "{{mysqlPassword}}"}},
             description="Also serves PlanetScale. Optional settings: port, tables, sslMode."),
        item("List the measurements of your own InfluxDB bucket", "POST", "/api/native-data/InfluxDBOASIS/sources",
             {"connection": {"url": "{{influxUrl}}", "token": "{{influxToken}}", "org": "{{influxOrg}}", "bucket": "{{influxBucket}}"}},
             description="Optional setting: measurements."),
        item("List the collections of your own PocketBase", "POST", "/api/native-data/PocketBaseOASIS/sources",
             {"connection": {"url": "{{pocketbaseUrl}}", "email": "{{pocketbaseEmail}}", "password": "{{pocketbasePassword}}"}},
             description="Needs a superuser. Optional setting: collections."),
        item("List the tables of your own Turso database", "POST", "/api/native-data/TursoOASIS/sources",
             {"connection": {"url": "{{tursoUrl}}", "authToken": "{{tursoAuthToken}}"}},
             description="Optional setting: tables."),
        item("List the buckets of your own AWS S3", "POST", "/api/native-data/AWSS3OASIS/sources",
             {"connection": {"endpoint": "{{s3Endpoint}}", "accessKeyId": "{{s3AccessKeyId}}", "secretAccessKey": "{{s3SecretAccessKey}}"}},
             description="endpoint is the regional AWS origin; set region to match. AWSOASIS takes the DynamoDB settings."),
        item("List the buckets of your own Tigris", "POST", "/api/native-data/TigrisOASIS/sources",
             {"connection": {"endpoint": "https://fly.storage.tigris.dev", "region": "auto", "accessKeyId": "{{s3AccessKeyId}}", "secretAccessKey": "{{s3SecretAccessKey}}"}},
             description="The same settings as S3-compatible storage."),
        item("List the buckets of your own S3-compatible store", "POST", "/api/native-data/MinIOOASIS/sources",
             {"connection": {"endpoint": "{{s3Endpoint}}", "accessKeyId": "{{s3AccessKeyId}}", "secretAccessKey": "{{s3SecretAccessKey}}"}},
             description="Optional settings: sessionToken, region, buckets, prefix."),
        item("List the key patterns of your own Valkey", "POST", "/api/native-data/ValKeyOASIS/sources",
             {"connection": {"host": "{{redisHost}}", "password": "{{redisPassword}}", "patterns": "user:*"}},
             description="KeyDBOASIS, DragonflyOASIS and GarnetOASIS take the same settings as Redis."),
        item("List the buckets of your own Google Cloud Storage", "POST", "/api/native-data/GoogleCloudOASIS/sources",
             {"connection": {"accessToken": "{{gcsAccessToken}}", "projectId": "{{gcsProjectId}}"}},
             description="Or serviceAccountJson. Optional: buckets, prefix."),
        item("List exact public Azure Blob properties", "POST", "/api/native-data/AzureStorageOASIS/sources",
             {"connection": {"publicAccount": "azureopendatastorage", "publicContainer": "nyctlc",
                             "publicBlobNames": "[\"yellow/puYear=2018/puMonth=5/part-00000-tid-8898858832658823408-a1de80bd-eed3-4d11-b9d4-fa74bfbd47bc-426339-118.c000.snappy.parquet\"]"}},
             description="publicBlobNames selects one to eight exact public blobs in the stated Azure account and container."),
        item("List exact public Tigris object metadata", "POST", "/api/native-data/TigrisOASIS/sources",
             {"connection": {"publicBucket": "zeus-public",
                             "publicObjectKeys": "[\"helios/v1/helios-v1-historical-0.06-hourly.zarr/.zmetadata\"]"}},
             description="publicObjectKeys selects one to eight exact keys served by the official Tigris public domain."),
        item("List exact public AWS S3 object metadata", "POST", "/api/native-data/AWSS3OASIS/sources",
             {"connection": {"publicBucket": "noaa-goes19", "publicRegion": "us-east-1",
                             "publicObjectKeys": "[\"ABI-L2-CMIPF/2025/100/00/OR_ABI-L2-CMIPF-M6C01_G19_s20251000000208_e20251000009516_c20251000009586.nc\"]"}},
             description="publicObjectKeys is a JSON array with one to eight exact public object keys. Uses S3 HeadObject."),
        item("List exact public Google Cloud Storage object metadata", "POST", "/api/native-data/GoogleCloudOASIS/sources",
             {"connection": {"publicBucket": "cloud-samples-data",
                             "publicObjectNames": '["bigquery/us-states/us-states.csv"]'}},
             description="publicObjectNames is a JSON array with one to eight exact names in the public bucket."),
        item("List a selected Snowflake warehouse application table", "POST", "/api/native-data/SnowflakeOASIS/sources",
             {"connection": {"account": "{{snowflakeAccount}}",
                             "warehouse": "{{snowflakeWarehouse}}", "role": "{{snowflakeRole}}",
                             "programmaticAccessToken": "{{snowflakeProgrammaticAccessToken}}",
                             "database": "SNOWFLAKE_SAMPLE_DATA", "schema": "TPCH_SF1", "table": "REGION", "key": "R_REGIONKEY"}},
             description="Use a Snowflake account and role approved for read-only access to the selected table."),
        item("List a table in an owned Redshift warehouse", "POST", "/api/native-data/RedshiftOASIS/sources",
             {"connection": {"host": "{{redshiftHost}}", "database": "{{redshiftDatabase}}",
                             "username": "{{redshiftUsername}}", "password": "{{redshiftPassword}}",
                             "schema": "public", "table": "venue", "keyColumn": "venueid"}},
             description="Use an approved read-only account and the managed AWS endpoint. TLS verifies the server hostname."),
        item("List a table from Redshift COPY text", "POST", "/api/native-data/RedshiftOASIS/sources",
             {"connection": {"table": "venue", "keyColumn": "venueid",
                             "columns": '["venueid:smallint","venuename:text","venuecity:text","venuestate:text","venueseats:integer"]',
                             "fileBase64": "{{redshiftCopyFileBase64}}"}},
             description="Use an uncompressed UTF-8 file with the default Redshift COPY pipe delimiter."),
        item("List selected Moralis Ethereum transactions", "POST", "/api/native-data/MoralisOASIS/sources",
             {"connection": {"apiKey": "{{moralisApiKey}}", "transactionHashes": "{{moralisTransactionHashes}}"}},
             description="Enter one to eight Ethereum mainnet transaction hashes separated by commas."),
        item("List owned Moralis EVM stream metadata", "POST", "/api/native-data/MoralisStreamsOASIS/sources",
             {"connection": {"apiKey": "{{moralisApiKey}}", "streamIds": "{{moralisStreamIds}}"}},
             description="Use one to eight owned stream UUIDs."),
        item("List selected historical Nansen Ethereum balances", "POST", "/api/native-data/NansenOASIS/sources",
             {"connection": {"apiKey": "{{nansenApiKey}}", "address": "{{nansenWalletAddress}}",
                             "tokenAddresses": "{{nansenTokenAddresses}}", "fromUtc": "{{nansenFromUtc}}", "toUtc": "{{nansenToUtc}}"}},
             description="Use exact Ethereum token addresses and an approved UTC date range of at most 14 days."),
        item("List approved Privy wallet metadata", "POST", "/api/native-data/PrivyServerWalletsOASIS/sources",
             {"connection": {"appId": "{{privyWalletAppId}}", "appSecret": "{{privyWalletReadOnlySecret}}", "walletIds": "{{privyWalletIds}}"}},
             description="Use a read-only app secret and Privy-issued wallet IDs."),
        item("List a selected MotherDuck application table", "POST", "/api/native-data/MotherDuckOASIS/sources",
             {"connection": {"database": "{{motherduckNativeDatabase}}", "table": "{{motherduckNativeTable}}",
                             "keyColumn": "{{motherduckNativeKey}}", "readerToken": "{{motherduckNativeReaderToken}}"}},
             description="Optional schema defaults to main. Use a Read Scaling token for the selected database."),
        item("List the containers of your own Azure Blob account", "POST", "/api/native-data/AzureStorageOASIS/sources",
             {"connection": {"url": "{{azureBlobUrl}}", "sasToken": "{{azureBlobSasToken}}"}},
             description="Or accountName and accountKey. Optional: containers, prefix."),
        item("List the collections of your own Milvus", "POST", "/api/native-data/MilvusOASIS/sources",
             {"connection": {"endpoint": "{{milvusEndpoint}}", "token": "{{milvusToken}}"}},
             description="ZillizOASIS takes the same settings. Optional: database, collections."),
        item("List the databases of your own PouchDB Server", "POST", "/api/native-data/PouchDBOASIS/sources",
             {"connection": {"url": "{{pouchdbUrl}}", "username": "{{pouchdbUsername}}", "password": "{{pouchdbPassword}}"}},
             description="CouchDBOASIS takes the same settings."),
        item("List the types of your own ArcadeDB database", "POST", "/api/native-data/ArcadeDBOASIS/sources",
             {"connection": {"url": "{{arcadedbUrl}}", "username": "{{arcadedbUsername}}", "password": "{{arcadedbPassword}}", "database": "{{arcadedbDatabase}}"}},
             description="Optional setting: types."),
        item("List the key patterns of your own Upstash database", "POST", "/api/native-data/UpstashOASIS/sources",
             {"connection": {"url": "{{upstashUrl}}", "token": "{{upstashToken}}", "patterns": "user:*"}},
             description="Each pattern is a source."),
        item("List the namespaces of your own Pinecone index", "POST", "/api/native-data/PineconeOASIS/sources",
             {"connection": {"indexHost": "{{pineconeIndexHost}}", "apiKey": "{{pineconeApiKey}}"}},
             description="Needs a serverless index. Optional setting: namespaces."),
        item("List the collections of your own RavenDB database", "POST", "/api/native-data/RavenDBOASIS/sources",
             {"connection": {"url": "{{ravendbUrl}}", "database": "{{ravendbDatabase}}", "certificate": "{{ravendbCertificate}}"}},
             description="Optional settings: collections, certificatePassword."),
        item("List the key patterns of your own Vercel KV", "POST", "/api/native-data/VercelKVOASIS/sources",
             {"connection": {"url": "{{upstashUrl}}", "token": "{{upstashToken}}", "patterns": "user:*"}},
             description="The Upstash settings. PgVectorOASIS takes the PostgreSQL settings."),
        item("List the tables of a restored Litestream database", "POST", "/api/native-data/LitestreamOASIS/sources",
             {"connection": {"fileName": "app.db", "fileBase64": "{{sqliteFileBase64}}"}},
             description="Upload the SQLite file restored by Litestream."),
        item("List the tables of your own QuestDB", "POST", "/api/native-data/QuestDBOASIS/sources",
             {"connection": {"url": "{{questdbUrl}}", "username": "{{questdbUsername}}", "password": "{{questdbPassword}}"}},
             description="Optional setting: tables."),
        item("List the tables of your own BigQuery dataset", "POST", "/api/native-data/BigQueryOASIS/sources",
             {"connection": {"projectId": "{{bigqueryProjectId}}", "dataset": "{{bigqueryDataset}}", "accessToken": "{{bigqueryAccessToken}}"}},
             description="Or serviceAccountJson. Optional: tables, keyColumns."),
        item("List the tables of your own Oracle schema", "POST", "/api/native-data/OracleDBOASIS/sources",
             {"connection": {"host": "{{oracleHost}}", "serviceName": "{{oracleService}}", "username": "{{oracleUsername}}", "password": "{{oraclePassword}}"}},
             description="Optional settings: port, schema, tables."),
        item("List the collections of your own Couchbase bucket", "POST", "/api/native-data/CouchbaseOASIS/sources",
             {"connection": {"url": "{{couchbaseQueryUrl}}", "username": "{{couchbaseUsername}}", "password": "{{couchbasePassword}}", "bucket": "{{couchbaseBucket}}"}},
             description="Optional setting: collections."),
        item("List the key patterns of your own Redis", "POST", "/api/native-data/RedisOASIS/sources",
             {"connection": {"host": "{{redisHost}}", "password": "{{redisPassword}}", "patterns": "user:*"}},
             description="Optional settings: port, username, database, tls. Each pattern is a source."),
        item("List the collections of your own ArangoDB", "POST", "/api/native-data/ArangoDBOASIS/sources",
             {"connection": {"url": "{{arangoUrl}}", "database": "{{arangoDatabase}}", "username": "{{arangoUsername}}", "password": "{{arangoPassword}}"}},
             description="Optional setting: collections."),
        item("List the indices of your own Elasticsearch", "POST", "/api/native-data/ElasticsearchOASIS/sources",
             {"connection": {"url": "{{searchUrl}}", "apiKey": "{{searchApiKey}}"}},
             description="OpenSearchOASIS takes the same settings; username and password also work."),
        item("Preview the first records and the holons they would become", "POST", "/api/native-data/{{provider}}/sources/{{sourceName}}/preview?count=5",
             {"connection": MONGO_CONNECTION, "mapping": MAPPING}, description="Saves nothing."),
        item("Import one source", "POST", "/api/native-data/{{provider}}/sources/{{sourceName}}/import",
             {"connection": MONGO_CONNECTION, "mapping": MAPPING, "pageSize": 200, "maximumRecords": 1000},
             description="Running it again updates the same holons instead of creating new ones."),
        item("Import every source", "POST", "/api/native-data/{{provider}}/import-all",
             {"connection": MONGO_CONNECTION, "mappings": {"{{sourceName}}": MAPPING}, "pageSize": 200, "maximumRecordsPerSource": 1000}),
    ])
    saved = folder("Saved connections (encrypted with DNA OASIS.NativeImport.ConnectionEncryptionKey; refused if no key is set)", [
        item("List saved connection names", "GET", "/api/native-data/{{provider}}/connections",
             description="Names only. The settings and secrets are never returned."),
        item("Save a connection", "PUT", "/api/native-data/{{provider}}/connections/{{connectionName}}", MONGO_CONNECTION,
             description="Body is the connection settings for that provider. Name: 1-64 letters, digits, spaces, '-' or '_'. Limited by DNA OASIS.NativeImport.MaximumSavedConnectionsPerAvatar."),
        item("List sources using a saved connection", "POST", "/api/native-data/{{provider}}/sources", {"connectionName": "{{connectionName}}"},
             description="Send connectionName instead of connection. Sending both is refused (NATIVE_IMPORT_CONNECTION_AMBIGUOUS)."),
        item("Preview using a saved connection", "POST", "/api/native-data/{{provider}}/sources/{{sourceName}}/preview?count=5",
             {"connectionName": "{{connectionName}}"}),
        item("Import using a saved connection", "POST", "/api/native-data/{{provider}}/sources/{{sourceName}}/import",
             {"connectionName": "{{connectionName}}", "pageSize": 200, "maximumRecords": 1000}),
        item("Import every source using a saved connection", "POST", "/api/native-data/{{provider}}/import-all",
             {"connectionName": "{{connectionName}}"}),
        item("Delete a saved connection", "DELETE", "/api/native-data/{{provider}}/connections/{{connectionName}}"),
    ])
    mappings = folder("Saved mappings (how a source becomes holons)", [
        item("List saved mappings for a provider", "GET", "/api/native-data/{{provider}}/mappings"),
        item("Save a mapping", "PUT", "/api/native-data/{{provider}}/sources/{{sourceName}}/mapping", MAPPING),
        item("Delete a mapping", "DELETE", "/api/native-data/{{provider}}/sources/{{sourceName}}/mapping"),
    ])
    native = folder("Native Data import", native_get + [demo, own, saved, mappings])

    cql_filter = {"field": "Name", "scalar": "String", "operator": "Contains", "value": "coffee"}
    idem = [{"key": "Idempotency-Key", "value": "{{$guid}}", "description": "Required; use a new value for each new intent. Reusing one is refused with 409."}]
    cql = folder("CQL (POST a bounded JSON query; at most 32,768 bytes)", [
        item("Basic query", "POST", "/api/data/query-cql",
             {"provider": "{{provider}}", "filters": [cql_filter], "orderBy": "Name", "descending": False, "skip": 0, "take": 10, "includeMetadata": False},
             headers=idem),
        item("Scalar (count)", "POST", "/api/data/query-cql/scalar",
             {"provider": "{{provider}}", "operation": "LongCount", "filters": [cql_filter]}, headers=idem),
        item("Projection", "POST", "/api/data/query-cql/projection",
             {"provider": "{{provider}}", "filters": [cql_filter], "columns": [{"alias": "name", "field": "Name"}], "take": 10}, headers=idem),
        item("Draft a SQL-like query", "POST", "/api/data/query-cql/sql",
             {"query": "SELECT * FROM MongoDBOASIS WHERE Name LIKE '%coffee%' LIMIT 10", "execute": False},
             headers=idem, description="Compiles through WEB4. Review the typed request before enabling execution."),
        item("Draft Ask for a known record across providers", "POST", "/api/data/query-cql/ask",
             {"question": "Find the record with Id {{queryHolonId}} across the selected providers.", "execute": False,
              "pointLookupProviders": ["MongoDBOASIS", "Neo4jOASIS", "SQLLiteDBOASIS"]},
             headers=idem, description="Set queryHolonId to the exact record GUID. WEB6 drafts the query and WEB4 validates the named sources."),
        item("Draft Ask for matching names across providers", "POST", "/api/data/query-cql/ask",
             {"question": "Show up to 10 records with names containing coffee across the selected providers.", "execute": False,
              "rowSearchProviders": ["MongoDBOASIS", "Neo4jOASIS", "SQLLiteDBOASIS"]},
             headers=idem, description="Requires the WEB4 row-search Ask release and WEB6 inference. Drafts use only fields supported by every selected provider."),
        item("Draft Ask for the reviewed public Algorand catalogue", "POST", "/api/data/query-cql/ask",
             {"question": 'Show up to 3 public records from AlgorandOASIS with metadata.AlgorandAddress '
                          'matching any of these keys: "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAY5HFKQ", '
                          '"AAAAAAAAAATLOVN6WSNYBWSCZGEO4PS5BKS7KGB4PPJXA6WCTIII35HJZE", '
                          '"AAAAAAAAACV43GFSJHXLCG7ZLTNYZJJLUDOQT35CK4ZB74U3CGSAMNCUBA". '
                          'Use a query timeout of 30000 milliseconds.', "execute": False,
              "provider": "AlgorandOASIS", "publicExample": True},
             headers=idem, description="Use a sandbox with the reviewed Algorand catalogue enabled. WEB6 drafts the exact "
                                       "public request and WEB4 validates the scope before execution."),
        item("Run SQL over the original owner’s exact private copies", "POST", "/api/data/query-cql/sql",
             {"query": "SELECT * FROM MongoDBOASIS, Neo4jOASIS, SQLLiteDBOASIS "
                       "WHERE Id = '{{queryHolonId}}' LIMIT 3", "execute": True},
             headers=idem, description="Use the same queryHolonId as the typed federation request. Sign in as "
                                       "the original owner of the private record. The selected stores must be "
                                       "admitted for this sandbox session."),
        item("Read the original owner’s exact private copies", "POST", "/api/data/query-cql/federation",
             {"scope": "Named", "providers": ["MongoDBOASIS", "Neo4jOASIS", "SQLLiteDBOASIS"],
              "identityMode": "PreserveCopies", "take": 3, "maximumProviderAttempts": 3,
              "source": {"orderBy": "None", "take": 1, "includeMetadata": True,
                         "filters": [{"field": "Id", "scalar": "Guid", "operator": "Equal", "value": "{{queryHolonId}}"}]}},
             headers=idem, description="Set queryHolonId to a previously saved private record and sign in as its original "
                                       "owner. The result includes each admitted physical copy and its serving provider."),
        item("Federation across providers", "POST", "/api/data/query-cql/federation",
             {"scope": "CurrentDefault", "providers": [], "identityMode": "PreserveCopies",
              "source": {"filters": [cql_filter], "orderBy": "Name", "take": 10}, "take": 25}, headers=idem,
             description="The other routes (indexed, indexed/scalar, grouped, join, composition) take the Cql*V1Request shapes in "
                         "ONODE/.../Models/Data and are documented in Docs/Devs/CQL_WEB4_AND_STAR_CLI.md."),
    ])

    # Backend SQL set requests that are still pending qualification, kept as data beside this script.
    sets = json.loads((ROOT / "Scripts/native_data_postman_cql_sets.json").read_text(encoding="utf-8"))
    cql["item"].extend(sets["cql"])

    return {
        "info": {
            "name": "WEB4 Native Data, Sandbox and CQL",
            "description": "Native data import (including bring-your-own and saved connections), the public sandbox, and CQL. Generated by "
                           "Scripts/generate_native_data_postman.py: edit the script, not this file. No credentials are stored here; set "
                           "username, password, mongoUri and the other variables in a Postman environment.",
            "schema": "https://schema.getpostman.com/json/collection/v2.1.0/collection.json",
        },
        "variable": [
            {"key": "web4BaseUrl", "value": "https://dev.api.web4.oasisomniverse.one"},
            {"key": "bearerToken", "value": ""},
            {"key": "username", "value": ""},
            {"key": "password", "value": ""},
            {"key": "provider", "value": "MongoDBOASIS"},
            {"key": "sourceName", "value": "customers"},
            {"key": "connectionName", "value": "my-database"},
            {"key": "mongoUri", "value": ""},
            {"key": "mongoDatabase", "value": ""},
            {"key": "arangoUrl", "value": ""},
            {"key": "arangoDatabase", "value": ""},
            {"key": "arangoUsername", "value": ""},
            {"key": "arangoPassword", "value": ""},
            {"key": "searchUrl", "value": ""},
            {"key": "searchApiKey", "value": ""},
            {"key": "awsRegion", "value": "eu-west-2"},
            {"key": "awsAccountId", "value": ""},
            {"key": "awsAccessKeyId", "value": ""},
            {"key": "awsSecretAccessKey", "value": ""},
            {"key": "cqlHost", "value": ""},
            {"key": "cqlKeyspace", "value": ""},
            {"key": "cqlUsername", "value": ""},
            {"key": "cqlPassword", "value": ""},
            {"key": "firebaseUrl", "value": ""},
            {"key": "firebaseAccessToken", "value": ""},
            {"key": "supabaseUrl", "value": ""},
            {"key": "supabaseApiKey", "value": ""},
            {"key": "mysqlHost", "value": ""},
            {"key": "mysqlDatabase", "value": ""},
            {"key": "mysqlUsername", "value": ""},
            {"key": "mysqlPassword", "value": ""},
            {"key": "influxUrl", "value": ""},
            {"key": "influxToken", "value": ""},
            {"key": "influxOrg", "value": ""},
            {"key": "influxBucket", "value": ""},
            {"key": "pocketbaseUrl", "value": ""},
            {"key": "pocketbaseEmail", "value": ""},
            {"key": "pocketbasePassword", "value": ""},
            {"key": "tursoUrl", "value": ""},
            {"key": "tursoAuthToken", "value": ""},
            {"key": "s3Endpoint", "value": ""},
            {"key": "s3AccessKeyId", "value": ""},
            {"key": "s3SecretAccessKey", "value": ""},
            {"key": "gcsAccessToken", "value": ""},
            {"key": "gcsProjectId", "value": ""},
            {"key": "redshiftCopyFileBase64", "value": ""},
            {"key": "moralisApiKey", "value": ""},
            {"key": "moralisStreamIds", "value": ""},
            {"key": "nansenApiKey", "value": ""},
            {"key": "motherduckNativeDatabase", "value": ""},
            {"key": "motherduckNativeTable", "value": ""},
            {"key": "motherduckNativeKey", "value": ""},
            {"key": "motherduckNativeReaderToken", "value": ""},
            {"key": "privyWalletAppId", "value": ""},
            {"key": "privyWalletReadOnlySecret", "value": ""},
            {"key": "privyWalletIds", "value": ""},
            {"key": "nansenWalletAddress", "value": ""},
            {"key": "nansenTokenAddresses", "value": ""},
            {"key": "nansenFromUtc", "value": ""},
            {"key": "nansenToUtc", "value": ""},
            {"key": "moralisTransactionHashes", "value": ""},
            {"key": "snowflakeAccount", "value": ""},
            {"key": "snowflakeUser", "value": ""},
            {"key": "snowflakeWarehouse", "value": ""},
            {"key": "snowflakeRole", "value": ""},
            {"key": "snowflakeProgrammaticAccessToken", "value": ""},
            {"key": "azureBlobUrl", "value": ""},
            {"key": "azureBlobSasToken", "value": ""},
            {"key": "milvusEndpoint", "value": ""},
            {"key": "milvusToken", "value": ""},
            {"key": "pouchdbUrl", "value": ""},
            {"key": "pouchdbUsername", "value": ""},
            {"key": "pouchdbPassword", "value": ""},
            {"key": "arcadedbUrl", "value": ""},
            {"key": "arcadedbUsername", "value": ""},
            {"key": "arcadedbPassword", "value": ""},
            {"key": "arcadedbDatabase", "value": ""},
            {"key": "upstashUrl", "value": ""},
            {"key": "upstashToken", "value": ""},
            {"key": "pineconeIndexHost", "value": ""},
            {"key": "pineconeApiKey", "value": ""},
            {"key": "sqliteFileBase64", "value": ""},
            {"key": "questdbUrl", "value": ""},
            {"key": "questdbUsername", "value": ""},
            {"key": "questdbPassword", "value": ""},
            {"key": "bigqueryProjectId", "value": ""},
            {"key": "bigqueryDataset", "value": ""},
            {"key": "bigqueryAccessToken", "value": ""},
            {"key": "ravendbUrl", "value": ""},
            {"key": "ravendbDatabase", "value": ""},
            {"key": "ravendbCertificate", "value": ""},
            {"key": "oracleHost", "value": ""},
            {"key": "oracleService", "value": ""},
            {"key": "oracleUsername", "value": ""},
            {"key": "oraclePassword", "value": ""},
            {"key": "couchbaseQueryUrl", "value": ""},
            {"key": "couchbaseUsername", "value": ""},
            {"key": "couchbasePassword", "value": ""},
            {"key": "couchbaseBucket", "value": ""},
            {"key": "redisHost", "value": ""},
            {"key": "redisPassword", "value": ""},
            {"key": "redshiftHost", "value": ""},
            {"key": "redshiftDatabase", "value": ""},
            {"key": "redshiftUsername", "value": ""},
            {"key": "redshiftPassword", "value": ""},
            {"key": "pgHost", "value": ""},
            {"key": "pgDatabase", "value": ""},
            {"key": "queryHolonId", "value": "00000000-0000-4000-8000-000000000001"},
            {"key": "pgUsername", "value": ""},
            {"key": "pgPassword", "value": ""},
        ],
        "item": [folder("Sign in", [sign_in]), sandbox, native, cql] + sets["top"],
    }


if __name__ == "__main__":
    TARGET.write_text(json.dumps(collection(), indent=2) + "\n", encoding="utf-8")
    print(f"Wrote {TARGET.relative_to(ROOT)}")
