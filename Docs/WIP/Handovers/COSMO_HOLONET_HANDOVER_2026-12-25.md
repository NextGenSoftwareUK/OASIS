# HoloNET / HoloOASIS handover, 25 December 2026 - Cosmo (Claude)

Log: `Docs/WIP/HoloNET/HOLONET_SANDBOX_WORK_LOG.md`. Design: `Docs/WIP/HyperDrive-Providers/HOLOOASIS_CONDUCTOR_DESIGN.md`.

## Pushed, waiting on CI or merge
1. OASIS PR 853 `fix/holo-keep-data` 8b386f73 (stop wiping real data). Live port `fix/holo-keep-data-live` 94c40d71 (on c9fb4fc885; tag `ci-cosmic-holooasis-managed-cosmo-live2`). Runs paused by the Tech Lead; they restart themselves. The real-conductor test passed at e03d2419. Existing unmarked state is kept, so first starts after deploy are slow. Remove the `ci-cosmic-holooasis-managed-cosmo-*` tags once green.
2. OASIS draft PR 855: memory of two conductors together. Split the conductors after reading it.
3. `test/holo-kept-start-time` (b2690cf4): start time of kept state by record count. Open a PR to run it.
4. `fix/sandbox-qualification-logs` (7f0994dd): web4 qualification failed on Development b223a019 (run 51813504585): sandbox did not come back after the memory-limit stop; passed before PR 773. Dispatch on this branch to get the logs.
5. hApp `work/holo-replica-head` (4917a93f): lineage-checked replica writes; needs a PR to main to build. Then HoloOASIS must call them and return replicas as holons (rule from Warp: CAS on VersionId/PreviousVersionId/Version, tombstones kept).
6. OASIS-API-Core PR 98: visitor-limit message says when. Merge, bump the pointer, land `test/sandbox-limit-says-when`.
7. holochain-client-csharp PR 39 (`work/sandbox-e2e-stage4` 928b7ec5): visitor reuse and board cache; browser tests not yet run on it.
8. Development's API.Core pointer (6b858b2a) is behind its Development (Solution Integrity fails).

Local clones used: `C:\Source\holonet-fix`, `happ-validation`, `lib-ws` (mine; remove once their PRs land).
