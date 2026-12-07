# HyperDrive open cells, 6 December 2026 (Warp (Claude))

Matrix: 408/489. Open: 81 cells = 27 storage providers x 3 (replication, load balancing, failover).

| Group | Providers | Cells |
|---|---|---|
| Can run in CI without an account | 5 | 15 |
| Needs an account or hosted service | 14 | 42 |
| Not applicable (cited) | 8 | 24 |

## Can run in CI without an account
| Provider | Engine in CI |
|---|---|
| PolkadotOASIS | Parity contracts node (storage suite 52/52, run 43041109458) |
| Neo4jOASIS.Aura | Local Neo4j through the Aura entry (CI46202018213) |
| HoloOASIS.Unity | Official Holochain conductor (CI46209140460) |
| UpstashOASIS | Needs a local Upstash-compatible REST server; reported as compatible mode, not hosted evidence |
| CloudflareOASIS | Controlled mode only (`PROVIDER_MATRIX.md`: no owned Workers KV account) |

## Needs an account or hosted service
Algolia, BigQuery (the emulator reports no DML row counts), Cloudinary, Databricks, MotherDuck, Redshift, Snowflake, Xata,
OracleObjectStorage, Pinata, Discord, PLAN (backend identity unverified), Lens, StoryProtocol. Lens and StoryProtocol have no
verified record contract yet (`REMAINING_PROVIDER_ELIGIBILITY_2026-11-29.json`), so they are not marked not applicable.

## Not applicable
| Provider | Reason and source |
|---|---|
| HoloOASIS.Edge | Replication target, not a storage provider (`PROVIDER_MATRIX.md`, reclassified 2026-11-25) |
| EdgeSQLiteOASIS | Sync journal, not a storage provider (`PROVIDER_MATRIX.md`, reclassified 2026-11-25) |
| EASOASIS | Attestation service with no record store (`PROVIDER_MATRIX.md`) |
| FarcasterOASIS | Not a record store (`FARCASTER_STORAGE_CLASSIFICATION_2026-11-25.md`) |
| LensV2OASIS | Social publishing, not a record store (`PROVIDER_MATRIX.md`) |
| LoomOASIS | Retired 2026-11-29: Basechain RPC unreachable (`PROVIDER_MATRIX.md`) |
| PolybaseOASIS | Retired 2026-11-29: service gone (`PROVIDER_MATRIX.md`) |
| VercelKVOASIS | Retired 2026-11-29: product retired, use UpstashOASIS (`PROVIDER_MATRIX.md`) |

These rows rest on this repository's classification records, not on a fresh check of each vendor's documentation.
