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

## First run and correction

CI46239895640/source1157f5c4 compiled the real provider/tests, but both native cases failed at activation0/26 and the legacy case failed. The pinned July SDK's CorePaths.EXPLORER is /cdn-cgi/explorer, not the current documentation's /cdn-cgi/local/explorer. Requests therefore did not reach the native SQL API. No D1 pass/credit is recorded. Its5-second shutdown acknowledgement bound also failed; owned graceful/cache cleanup was not verified, no artifact published, and the ephemeral runner reports orphan-process cleanup. No laptop runtime/files were created.

Corrected the new factory to accept an explicit version-matched loopback Explorer API root ending in /api/; it appends only the actual D1 raw resource path, with no probing fallback or hostname rewriting. CI obtains the pinned root from its owned SDK configuration and verifies the first-party OpenAPI raw route before building. Graceful shutdown has an explicit35-second bound, and compact reports/server errors are published even when shutdown fails. Failed cleanup never earns true cleanup flags. Legacy presence now uses indexed/limited SELECT1 rather than scanning a populated table with COUNT(*). The three changed-provider checks are rerun because no D1 acceptance exists yet; no previously accepted other-provider suite is replayed.

## Retained native pass; shutdown root cause isolated

CI46240324621/sourcec71d6ed0 passes3/3:26sync+26async,2fresh-provider key modes and legacy preservation/refusal. Artifact15301852620(3200bytes/SHA25605d812ef4d46afab7c584bbbb1639a74319beb3ec0b1f6bff5256f3b318978c9) verified in RAM retains all three proofs and official OpenAPI identity. The enclosing job is red solely because shutdown acknowledgement/native independent observation/cache cleanup were not established. No native baseline increment yet.

Pinned SDK src/index.ts registers a synchronous exitHook that immediately disposes workerd; its comments state that asynchronous operations will not finish from that exit hook. SIGTERM therefore invalidated the engine before our asynchronous observer could query/dispose it, and extending the timeout did not fix that invariant. Normal shutdown now uses an owner-bound atomic control file, observes the still-running native SDK, awaits the public mf.dispose API and then acknowledges completion. No vendor patch, alternate storage or retry. SDK OS-temp directories are contained under the owned fixture via TMPDIR/TMP/TEMP.

Only a real SDK lifecycle write/read/delete/observation/disposal check runs next. Provider source is unchanged fromc71d6ed0; the52storage checks,2fresh keys and legacy case are retained without replay. Graceful server/engine stop, empty independent native tables and exact runtime/cache/build cleanup remain required before acceptance.

## Explicit shutdown established; native observer failure remains

Lifecycle-only46240737109/sourcee9dbe335 verifies real native write/read/delete and correct owner-bound request/public disposal. All owned server/fixture/cache/ignored-output cleanup flags true. Artifact15301936775(1382bytes/SHA2562d57d7826b0e592fc4b06c10e2db0e3cab6bfcf36a100247a99d1c3cfd2748a6) verified in RAM; no52suite or legacy-case replay. Independent SDK observation returned an Error before counts could be recorded. Do not label that as nonempty storage or increment132/163. Capture exact observer stage/error next without changing provider source or retrying accepted provider suites.

A lifecycle-only success will diagnose the host but cannot retroactively prove the original52-case fixture's independent native tables were empty. Before a D1 native acceptance increment, run the required final coupled native cohort with independent same-fixture count0 and complete cleanup; retain the already verified unchanged legacy-preservation proof separately. No other provider's accepted tests need replay.

## Observer root cause; required coupled release gate

Diagnostic46240942561/source16b489c8 verifies cleanup again and identifies D1's exact error: not authorized to use function sqlite_version. The record count query had completed; the optional version diagnostic aborted observation before its result was retained. Remove that unsupported diagnostic entirely rather than adding an error-driven alternate query. Native identity remains the unmodified integrity-pinned first-party Miniflare/workerd D1 binding/OpenAPI; no plain SQLite substitute.

Artifact15302136324(1459bytes/SHA256608f81568df48f333e8130b7ae62aa411891e2da8f10a58144cb56df2c0fc88d) verified in RAM, all owned cleanup true, no storage-suite replay. Next run only the required two native CoreStorage cases with independent same-fixture native count0/public SDK disposal/cache cleanup. The unchanged legacy preservation case is retained from46240324621 and excluded from this filter. This final coupled gate is necessary because the original52-case fixture's independent native observation never completed; a separate lifecycle fixture cannot establish its raw absence. Baseline remains132/163 until this gate passes. Shipping provider source is unchanged fromc71d6ed0.

## Final native acceptance —133/163

CI46241178097/job141278087641/source214e9e94 succeeds2/2native CoreStorage cases,52/52total,2fresh-provider keys, independent same-fixture SDK count0, public SDK disposal/closed listener and all owned runtime/cache/ignored-output cleanup. Original52-case functional-only/red evidence remains historical; it was not counted as complete. The final coupled gate was required because previous same-fixture raw absence was unobserved. The unchanged legacy-preservation case was excluded and retained from46240324621; no other accepted provider suite replayed.

Artifact15302326007(3545bytes/SHA2568006b29027bbe34489b34ac65ebd38396da406e72096b49b69bdfe987cbade7c) verified entirely in RAM. Compact report Docs/WIP/HyperDrive-Providers/NativeEvidence/cloudflared1oasis-native-2026-11-29.json, blob424121de41da2c846ea4c2770cb6734aca7e7124, SHA2568917f16a26a0f698ceaa32a2852656c660300faa5d04614c2dfa7aa1d84824bf. Native baseline133/163, registry133/133; all hosted/legacy migration/current-runtime/other-interface/global gates remain separate.

Before integration, Development advanced to5013a54e/Core7be9563b. Peer48changed paths are disjoint from these12D1 paths. Preserve peer source, paired manifest and packaging mode/lock changes; Core diff is CQL model/projection work and one inverse-collection exclusion from metadata projection. Run combined shipping compiler only, without replaying peer native19 or D1 storage cases. No local SDK/runtime/build/env/database/results, shared Atlas or owner action. Latest laptop observation34.52GiBfree;5/5inactive worktrees remain removed, two active protected.

## Combined source accepted for publication

Combined shipping STAR API compiler46241800658/sourcee35c30fc passes against Core7be9563b; owned outputs/cache absent and0backend calls. Artifact15301744130(399bytes/SHA2565be8462f5b0fb82388d3e8e040f3f606f514b68f3dd8550d10c23933ec4951a6) verified in RAM; compiler selected shipping STAR API only, not MCP/wallet/tariff or backend cases. Peer5013a54e/Core7be9563b, paired manifest, packaging modes and SDK lock changes are preserved. No provider/native/CQL accepted-suite replay. Refreshed remaining-provider snapshot removes four accepted cohorts from34to30while retaining previous classifications and scoped acceptance limits. Latest laptop34.50GiBfree; no new local output or owner action.
