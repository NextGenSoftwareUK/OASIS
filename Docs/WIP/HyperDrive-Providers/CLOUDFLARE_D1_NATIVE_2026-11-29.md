# Cloudflare D1 native continuation —29November2026

Claim local:gpt-hyperdrive, work/gpt-cloudflare-d1-native, based on verified Developmentfbab623d. Hosted-only Cloudflare account claim remains separate. Refreshed claims and physical COSMIC status before taking this unclaimed local-engine work. Native baseline132/163 unchanged.

## Root cause and shipping design

The prior adapter duplicated storage semantics, ignored child-save flags, serialized through a plain interface projection and could convert failed aggregate reads into successful empty metadata/export results. Replace that policy once with the existing shared canonical record/graph/index/version owner; preserve the public three-argument hosted constructor and provider identity. The local factory is explicit, loopback-only and talks to Cloudflare's own Explorer raw API. Raw/object result formats are selected by configuration, not parsing fallbacks. All SQL values are bound parameters; exact prefix matching is server-side.

The canonical v2 table is separate from the old three-table layout. Activation refuses a populated legacy layout before creating the canonical table, preserving all original data. A real migration remains engineering work before any populated legacy rollout; no silent empty-catalogue switch or duplicate legacy-read path. One bounded native preservation case verifies that refusal/data retention and cleans only its owned row.

## Real backend and evidence plan

Official miniflare4.20260730.0, npm integrity sha512-1Z9SB9r/o//80UA02Re3QhtcecSHAyAjf5EcKBfQVlQrCg7Miy79hl2PvtkwFLIaJ5rcrOPdDcRr577okwZPsg==. Official tag resolves96fd16f0e06e82eb99001c70e4935e992e69cb87; reviewed Explorer API/resources/d1.ts and its real backend tests. SDK starts unmodified workerd/D1 with an actual persistent native database and first-party local Explorer; no fabricated management server, request interception or plain SQLite substitute.

Run only26sync+26async new-provider checks,2fresh-provider native key modes and1legacy-preservation check. Native SDK independently verifies record/legacy counts0 and actual SQLite engine; listener/process/native state/caches/output cleanup is required. No accepted other-provider suite is replayed. Managed API/authentication/replication/durability/legacy migration and other-interface gates remain open.

## Resources and coordination

No local SDK/runtime install, build, download, environment, database, results or new physical worktree. All SDK package/store/cache/compiler outputs are confined to one owned ephemeral CI runner, with build and cleanup producer leases and bounded .NET workers. Gitlinks/manifest and source/deployed DNA unchanged; no secret copied or account/payment requested. Shared Atlas/protected535/543 untouched. Last laptop observation34.56GiBfree; five inactive worktrees removed, two active protected. Publication/evidence pending actual CI results.
