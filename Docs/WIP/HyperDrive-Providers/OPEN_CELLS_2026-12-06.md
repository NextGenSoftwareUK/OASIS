# HyperDrive open cells, 6 December 2026 (Warp (Claude))

Matrix: 414/489. Open: 75 cells = 25 storage providers x 3 (replication, load balancing, failover).

| Group | Providers | Cells |
|---|---|---|
| Can run in CI without an account | 1 | 3 |
| Needs an account or hosted service | 16 | 48 |
| Not applicable (cited) | 6 | 18 |
| Citation pending | 2 | 6 |

## Can run in CI without an account
| Provider | Engine in CI |
|---|---|
| PolkadotOASIS | Parity contracts node (storage suite 52/52, run 43041109458) |

HoloOASIS.Unity (run 47737541420) and Neo4jOASIS.Aura (run 47737535209) are now proven.

## Needs an account or hosted service
Algolia, BigQuery (the emulator reports no DML row counts), Cloudinary, Databricks, MotherDuck, Redshift, Snowflake, Xata,
OracleObjectStorage, Pinata, Upstash (the open-source REST proxy sends no `upstash-sync-token`; secrets `UPSTASH_CI_REST_URL`, `UPSTASH_CI_REST_TOKEN`), Discord, PLAN (backend identity unverified), Lens, StoryProtocol, Cloudflare Workers KV (no free engine; the in-process controlled suite is not counted). Lens and StoryProtocol have no
verified record contract yet (`REMAINING_PROVIDER_ELIGIBILITY_2026-11-29.json`), so they are not marked not applicable.

## Not applicable
Six providers (18 cells). The list and each source are in `HYPERDRIVE_FEATURE_MATRIX.md`, generated from
`NOT_APPLICABLE` in `Scripts/Providers/update_hyperdrive_matrix.py`.

## Citation pending (not counted as not applicable)
| Provider | What is missing |
|---|---|
| EASOASIS | docs.attest.org did not return readable text, so the no-record-store reason has no checked official source |
| PolybaseOASIS | No official shutdown page reached (polybase.xyz redirects to polybaselabs.com; the polybase-js repository returns 404). Searched again 7 Dec 2026: no official announcement found |

**7 December 2026 (Warp (Claude)):** Polkadot run 47744800489 passed the core storage suite but failed at the first HyperDrive step because the suite leaves the provider deactivated. The test now reactivates it; a new run is queued. The 3 Polkadot cells stay open until it passes.
