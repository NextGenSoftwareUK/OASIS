# Current HyperDrive/provider release gates

Updated 2026-11-30. The retained Fastly Viceroy receipt raises the scoped native baseline to 134/163. Start with [current provider status](CURRENT_STATUS.md), the [provider matrix](PROVIDER_MATRIX.md) and [Actions for David](../Release%20and%20Status/ACTIONS-FOR-DAVID.md).

## Current phase

Provider implementation and native capability verification precede global routing checks. The provider matrix tracks each storage baseline, capability check, hosted dependency and remaining acceptance gate.

## Open gates and next action

| Gate | Current blocker / next action |
|---|---|
| ThreeFold QSS | [First-party QSS S3-CAS source](https://github.com/threefoldtech/qss_s3_cas/blob/87d65ecbf7fd63fea47e538e5c7e25048794e036/s3-cas/src/s3fs.rs) supports an isolated local gateway. The pinned PUT and DELETE handlers do not apply revision preconditions. ListObjectsV2 omits the completion flag and reports the requested page size as key count. The shipping S3 backend requires atomic conditional mutation and explicit, consistent pagination. Verify these gaps against the unmodified gateway before running the provider baseline. Managed QSS and native provider acceptance remain open. |
| Cloudflare D1 | Explicit local Explorer factory passes52/52+2fresh-key modes on unmodified Miniflare/workerd in final coupled46241178097; independent native records0/public SDK disposal/all cleanup true. Default soft Guid/key retention and explicit purge also pass2native modes46243576954, SDK count0/cleanup without replaying52. Existing legacy rows are preserved/refused; migration and hosted API/authentication/global durability/other-interface/current-runtime gates remain open. Combined shipping STAR API compiler46241800658/sourcee35c30fc passes against Core7be9563b; owned outputs/cache absent and0backend calls. |
| LanceDB embedded / managed cloud | Embedded SDK0.41.0 passes52native checks and2provider-key modes; green46231538878 verifies derived record/type/exact decimal and14ownership controls, cleanup true. Legacy unconfigured cloud examples removed. Managed key/value table provisioning, legacy-table migration, hosted durability and other interfaces remain open. |
| Fastly KV | The official local Viceroy runtime passed 26 sync and 26 async checks and owned cleanup. Managed Fastly KV still requires hosted credentials and durability verification. [Native run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46383230051/job/141727097620) |
| Netlify Blobs | Explicit public uncached runtime factory passes52/52+2key modes on unmodified official11.1.12 server in CI46238679086; independent native files0/all cleanup true. Original API discards prefix parameters and its46213236778failure is retained. No failure fallback/client filtering/vendor patch. Managed global consistency/durability/IAM/current runtime and other interfaces remain separate. |
| Nile | Official Nile CI46234560520passes52/52plus2Nile-key modes, independently empty native tables and all owned cleanup. Mandatory builtin/fresh-session profile fixes unsupported discovery/reset while keeping Serializable.1218ms sync/2214ms async ordinary suite time; hosted/TLS/tenant isolation/other interfaces/global routing remain separate. |
| SOLID storage | An isolated Community Solid Server pod passed the shared storage suite. Access to the original protected fixture is still required for verification against its retained data. Hosted storage and COSMIC acceptance have separate evidence. |
| Holo Unity portable wrapper | Actual admin-discovery constructor CI46209140460passes52/52plus2Holo-key modes on official0.7.1, with native fixture/conductor/cache/output cleanup. Core portable build fixed in5files; no separate provider identity. Android/player/multi-device/hosted/other interfaces remain open. |
| Native registry evidence | Original missing receipts70/70recovered without reruns;133/133accepted project rows now hash-bound. This closes evidence reconciliation, not remaining provider/global reliability gates. |
| Neo4j Aura compatibility entry | Actual changed constructor passes52/52plus2provider-key modes in46202018213 on local official Neo4j; zero application data and validated admission marker. Same canonical identity; hosted/TLS/old API/data acceptance separate. |
| Zilliz REST v2 adapter | Real Milvus CI46203812436 passes52/52plus2Zilliz-key modes, independently empty collections and owned cleanup. Managed Zilliz Cloud/TLS/IAM/retained-data/other interfaces remain separate. |
| Deno KV | Official denokv0.14.0 CI46198707620 passes52/52plus2provider-key modes, physical KV rows0 and owned cleanup. Hosted account/TLS/retained-data/other-interface gates remain separate. |
| FlyIO PostgreSQL adapter | CI46196363775 passes52/52plus2provider-key modes on official PostgreSQL, empty native tables and owned cleanup. Actual hosted Fly/TLS/PgBouncer/full-interface gates remain separate. |
| Fauna | Official local Fauna6.6.0 CI46195023225 passes52/52 with native empty-store readback and owned cleanup. Hosted/retained-data/full-interface gates remain separate. |
| Cloudflare KV |52controlled core checks/25controls; native credentials absent at inspected locations. Eventual consistency, same-key rate limit and no CAS/transactions remain contract gates; see CLOUDFLARE_KV_STORAGE_BASELINE.md |
| Oracle cloud | Local Oracle 52/52 is not Autonomous Database or OCI Object Storage acceptance. Need protected OCI profile/key, region/namespace/test bucket and database connection/wallet |
| Azure Blob hosted acceptance | Local automatic baseline52/52 +111controls passes; graceful stop persists0blobs/blocks. Real Azure account/IAM/cloud durability acceptance remains separate; see AZURE_BLOB_STORAGE_BASELINE.md |
| AWS S3 / hosted AWS | Need explicit test bucket/region, protected credentials and persisted storage key; billable-request policy/configuration remains separate. Local DynamoDB 52/52 is not hosted acceptance |
| EVM family | AvalancheGo and BSC Parlia passed the shared storage suite. BSC also passed native NFT mint, transfer and burn plus the standard Hardhat deployment. Hosted writable fixtures, older deployments and original uncertain outcomes remain open. |
| IPFS | Fresh Kubo fixtures passed restart and concurrent publication. The original Kubo repository and protected key are needed for historical-data recovery and compatibility checks. |
| Cosmos blockchain | Fresh native wasmd passed 52/52 through CosmJS with no fixture keys remaining. The original retained wasmd fixture and hosted writes remain separate acceptance gates. |
| Solana | Fresh Agave 4.3.0 passed both shared storage modes and CI confirmed fixture cleanup. The original memo-chunk recovery and hosted writes remain open. |
| Polkadot | Official Parity contracts node v0.42.0 passed 52/52 through the shipping bridge and independently empty contract storage. Hosted writes and retained-ledger compatibility remain open. [Native run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/43041109458) |
| TON | Local TVM passed 52/52 in both modes through the shipping provider. Public-network storage writes and the hosted lifecycle remain open. Hosted CQL read evidence is scoped separately. |
| EOSIO | Official Antelope Spring passed 52/52 shared storage checks. The native avatar and holon CRUD plus avatar-detail update and deletion also passed with exact cleanup. Hosted storage and retained deployment checks remain open. [Native detail run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/43026743854) |
| Hedera / Hashgraph | Official Hiero consensus 0.72.0 passed 52/52 across two disposable ledgers with independent empty-key checks. The original testnet deployment receipt was also read through the shipping provider. Funded testnet writes and hosted storage remain open. [Native run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/43056077700) |
| SQL Server | SQL Server 2022 Linux passed 52/52 with independent cleanup of the six current and history tables. The shipping BootLoader also registered, activated and deactivated the provider on isolated LocalDB. Hosted WEB4 activation and lifecycle remain open. [Native storage run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/43050650521) · [BootLoader receipt](NativeEvidence/sqlserver-bootloader-localdb.complete.json) |
| Base | Both public mainnet wallet modes and wrong-chain rejection passed through the shipping provider. The legacy decoder regression also passed. Signed Sepolia storage and legacy endpoint compatibility remain open. [CI evidence](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/43100139322) |
| Optimism | Both shipping wallet modes passed on the official mainnet RPC and rejected a wrong chain ID without activating storage. The signed OP Sepolia lifecycle and legacy endpoint verification remain open. [Wallet CI result](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/43106297359) |
| SQLite remaining interfaces | SQLite passed 52/52 and focused import, graph and encrypted-wallet checks. See the provider matrix for the exact test scope. |
| Redis-compatible storage | Valkey9.0.4 native52/52 accepted. Existing KeyDB/Dragonfly CI45753785312 passed52/52 each and independently empty keyspaces; provider trees match current source. Garnet2.2.5 native52/52 is accepted in CI46122538895 with zero skips, independent DBSIZE0 and exact owned cleanup. Hosted durability/restart/all-interface acceptance remains open. |
| Firebase Realtime Database | Current Development `d91bf074fa16` passed official RTDB 4.11.2: 26 sync + 26 async checks, native graph/deletion and acknowledgement checks, with exact cleanup. Hosted rules and retained-data compatibility remain separate. [Current native run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46099124837) |
| Turso | Same Development source passed 26 sync + 26 async checks on an isolated pinned libSQL server, plus avatar rollback and wallet selectors; no skips, owned container/database/output removed. Hosted credentials and lifecycle remain separate. [Current native run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46099193518) |
| PocketBase current-source acceptance | Development6426cde360bd passed26sync+26async, native tombstone checks and owned cleanup. [Current run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46103379382). Hosted rules remain separate. |
| Composing-provider storage keys | Eclipse46101901966, Telos46101946563 and SEEDS46101275004 pass both native modes and key/update round trips. Original6c95573c reused and canonical EOSIO paths fixed; public-network/hosted acceptance remains separate. |
| Miden delivery | CI46106768815 passed52/52 plus native SDK lifecycle on published shipping assets. Deterministic stores retain signing journals; owned worker/CI outputs cleaned. Hosted custody remains MIDEN-HOSTED1. |
| Public ProviderSwitcher | Canonical registry/selection and activation-before-publication fixed in Core907cd4b. Shipping WEB4 build46109274477 and real SQLite/LocalFile switch regression46109531969 passed2/2, zero skips. Hosted/cross-capability/global gates remain separate. |
| Search/vector baseline reconciliation | Elasticsearch/Qdrant46111639871and Typesense46114331452passed52/52 each on real pinned backends with independent empty stores. Meilisearch46117709175/Solr46117714885/Weaviate46118279343passed current-source52/52, zero skips and owned cleanup. OpenSearch45721795632is a source-matched retained52/52 receipt, not a rerun or current shared-graph certification. Hosted/full-interface gates remain open; see matrix/hash-bound receipts. |
| Raw evidence | Writers redirected by `d70625e86`; unpublished ActivityPub proofs moved to TestResults. Linked legacy evidence remains; existing working-tree line-ending hashes are not Git-blob hashes |
| Integration | ActivityPub published separately as `00235929a`; batch verified scoped changes into Development, preserving user/Core/submodule work |

## Remaining verification

The scoped native baseline is 134 of 163 storage or specialized projects, with 29 eligibility rows open and 75 non-storage projects among the 238 tracked projects. Hosted and all-interface certification are tracked separately. Requalification/reconciliation does not add provider credit. Current source/deployment acceptance is recorded separately.

- All relevant provider interfaces, hosted credentials/IAM/durability and federation/authenticated social actions need their own evidence.
- Global V2 failover, load balancing and replication follow acceptance of the eligible providers.
- Contract/fee/crash-recovery depth follows breadth. Legacy implementation gaps remain documentation-only.
- Carry-forward owner actions not revalidated in this docs checkpoint: CoinGecko credential rotation/live quotes, Hedera test funding, authenticated ActivityPub search token. Consult their scoped audits when that work resumes; no secret values belong in docs/chat.

## Historical checkpoints

- Dynamo path relocation (`f446b70a2`): AWS/Dynamo 52/52 each, factory27, all five raw tables empty; stopped DB compacted to 43,008 bytes.
- LocalFile native52/52 and20controls pass; both current directories empty, original failed fixtures preserved; details in LOCALFILE_STORAGE_BASELINE.md.
- SOLID canonical build passed, both schedules blocked before native by missing protected files; no identity/key/ACL change.
- ActivityPub `00235929a`: capability5/5 and controlled291; source/PDB and final proof hashes reverified. Generic record storage unsupported; authenticated/social mutation gates open.

Keep this summary below 150 lines and roll old milestone entries into the archive. The complete pre-trim chronology is preserved verbatim in [Archive/HYPERDRIVE_V2_CURRENT_RELEASE_GATES.md](Archive/HYPERDRIVE_V2_CURRENT_RELEASE_GATES.md); read it only for a specific historical issue. [Archive hashes](Archive/ARCHIVE_INDEX.md).
