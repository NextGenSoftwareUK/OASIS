# NileOASIS

Shared, non-tenant OASIS avatar/avatar-detail/holon storage uses the real Npgsql9.0.3 PostgreSQL client and canonical PostgreSQL CRUD/history/graph/index/acknowledgement paths. Provider storage keys carry the Nile identity.

Pass an explicit protected Npgsql connection string to NileOASIS(string connectionString). Authentication/TLS/database settings remain caller-owned. The adapter uses one owned data source with builtin-type loading and fresh physical sessions: the verified official Nile engine rejects default catalogue discovery and the pool-reset protocol (SQLState0A000). It does not skip reset on reused sessions or switch profile after errors. Other PostgreSQL providers retain normal connection pooling. All physical OASIS columns use builtin UUID/text/bool/int/timestamptz; application metadata stays canonical JSON.

Deactivation releases the owned data source and permits activation again. Dispose/DisposeAsync permanently release it and reject reuse. No new DNA setting or deployed variable was introduced. Client pool throughput and managed-cloud latency are not certified by a local suite; standard native elapsed time is retained without benchmark loops.

Official driver startup46232593279 and exact conformance-payload session comparison46234172881 passed their diagnostic scopes. A real public save/native read and serializable transaction/isolation readback/rollback passed46233678970. These do not replace native52-check acceptance, which remains pending after this profile repair. Managed account, tenant isolation, retained data, other interfaces and global HyperDrive gates remain separate. Exact frozen receipts and decisions are in Docs/WIP/HyperDrive-Providers/NILE_PROTOCOL_DIAGNOSIS_2026-11-29.md of the parent repository.
