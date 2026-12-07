# HyperDrive open cells, 6 December 2026 (Warp (Claude))

Matrix: 408/489. Open: 81 cells = 27 storage providers x 3 (replication, load balancing, failover).

| Group | Providers | Cells |
|---|---|---|
| Can run in CI without an account | 4 | 12 |
| Needs an account or hosted service | 15 | 45 |
| Not applicable (cited) | 6 | 18 |
| Citation pending | 2 | 6 |

## Can run in CI without an account
| Provider | Engine in CI |
|---|---|
| PolkadotOASIS | Parity contracts node (storage suite 52/52, run 43041109458) |
| Neo4jOASIS.Aura | Local Neo4j through the Aura entry (CI46202018213) |
| HoloOASIS.Unity | Official Holochain conductor (CI46209140460) |
| UpstashOASIS | Needs a local Upstash-compatible REST server; reported as compatible mode, not hosted evidence |

## Needs an account or hosted service
Algolia, BigQuery (the emulator reports no DML row counts), Cloudinary, Databricks, MotherDuck, Redshift, Snowflake, Xata,
OracleObjectStorage, Pinata, Discord, PLAN (backend identity unverified), Lens, StoryProtocol, Cloudflare Workers KV (no free engine; the in-process controlled suite is not counted). Lens and StoryProtocol have no
verified record contract yet (`REMAINING_PROVIDER_ELIGIBILITY_2026-11-29.json`), so they are not marked not applicable.

## Not applicable
Six providers (18 cells). The list and each source are in `HYPERDRIVE_FEATURE_MATRIX.md`, generated from
`NOT_APPLICABLE` in `Scripts/Providers/update_hyperdrive_matrix.py`.

## Citation pending (not counted as not applicable)
| Provider | What is missing |
|---|---|
| EASOASIS | docs.attest.org did not return readable text, so the no-record-store reason has no checked official source |
| PolybaseOASIS | No official shutdown page reached (polybase.xyz redirects to polybaselabs.com; the polybase-js repository returns 404) |
