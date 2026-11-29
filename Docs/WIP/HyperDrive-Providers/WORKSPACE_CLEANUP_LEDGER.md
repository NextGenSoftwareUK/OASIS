# HyperDrive workspace cleanup ledger

Updated 29 November 2026 UTC. Previous ledger retained byte-for-byte in [the checkpoint archive](Archive/WORKSPACE_CLEANUP_LEDGER_CHECKPOINT_2026-11-29.md).

## Emergency laptop cleanup

Removed 8,954 verified ignored/untracked compiler-output files from project bin/obj folders within C:/Source/OASIS2-dead: approximately 2.79 GiB. Checks found no running .NET/MSBuild/testhost/OASIS application processes. Individual files were removed after Git check-ignore confirmation because git clean dry-runs broadened even file selections to whole ignored bin directories. Source, tracked TestResults, DNA, keys and databases were preserved; 588 protected file copies across the inspected outputs were excluded.

Disk free reached 29.85 GiB after the first 1,800 files (2.62 GiB), and 32.4 GiB was observed later. Concurrent cleanup also freed space; it is not credited to this session. No local runtime, build, environment or download was created.

## Old worktrees — integration before removal

One already-integrated checkout has been removed after preserving its private/configuration files. Preserve unique commits and local configuration before removing the others. Main COSMIC/CQL checkout remains active and protected.

| Checkout | Review |
|---|---|
| C:/Source/OASIS2-dead | Unique local commit1669afab removes45commented source files; ONODE.Core and STAR gitlinks differ from its original parent. Submodule working trees inspected clean. Source review/integration pending. |
| C:/Source/OASIS2-miden | Clean checkout, unique local Miden commits through0289f57c. Compare with accepted shipping Miden before integrating; do not overwrite newer source. |
| C:/Source/OASIS2-trackers | Clean checkout, six unique capability commits through9d038517. Review/integrate before removal. |
| C:/Source/OASIS2/.claude/worktrees/docs-hosting-9f52eb | REMOVED: HEADd91bf074 already in Development;91protected files/1,788,969bytes preserved under C:/Source/.cleanup-preserved-worktrees/2026-11-29/docs-hosting-9f52eb. Path and Git registration absent; preserved file sizes verified. CLI timed out; completion verified independently. |
| C:/Source/OASIS2/.claude/worktrees/web4-memory-654103 | Unique WEB4 on-demand sidecar and documentation commits through71656b63; preserve local settings and review before integrating/removing. |

## Remaining engineering work

Native provider baseline129/163, registry129/129, OPORTAL23/23selected journeys and45/45source inventory remain scoped. Netlify native qualification is not accepted. Shared Atlas and protected535/543unchanged. Owner actions remain in ACTIONS-FOR-DAVID.md. Read-only tool timeouts/reset did not authorize deletion; no old worktree was silently discarded.

## Resumed source-only cleanup

All99previously staged deletions are still entirely commented-out files in current shipping source (45root,31ONODE.Core,23STAR). All14affected projects have no explicit Compile Include. Current paired compiler qualification is pending; no native/backend suite replay. Source hashes and original commit identities are in OLD_WORKTREE_COMMENT_CLEANUP_2026-11-29.json. The original Git push timed out but remote readback later confirmed1634b687was published; no repeated Development push or history rewrite was used.
