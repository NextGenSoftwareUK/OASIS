# Track 5 HyperDrive handover - 2026-12-05 (Warp (Claude))

Branch `work/hd-matrix-wiring`, worktree `.claude/worktrees/hyperdrive-f221b6`. Work log: `Docs/WIP/HyperDrive-Providers/CURRENT_STATUS.md`.

## State

- Every test that calls HyperDrive is run by a workflow, or the provider is on the hosted-only list in ACTIONS-FOR-DAVID.
- CI triage after the 05:05 UTC API reset:
  - Convex: passes (image moved to `ghcr.io/convex/convex-backend`).
  - BigQuery: dataset now created; the save still fails. 8e493a04cb makes the error name its cause; read it from the next run and fix.
  - SOLID: Content-Type on GETs fixed (reproduced). Next error was "An account needs at least 1 login method"; 8e493a04cb registers a password login first.
  - Holo Unity: tests pass but port 65464 stayed open after teardown. 8e493a04cb stops HoloOASIS auto-starting/shutting down a caller-owned conductor (HoloNETDNA defaults were true). bd027f8dc6 / 339712c9ac make the Unity and Desktop workflows rerun on provider changes.
- Cosmos escrow deployment test now reads `OASIS_COSMOS_STORAGE_WASM` (925274d0be).
- DuckDB save-ack regression: proposed as its own session (task_0f23b226), not started.

## Next

1. Read the results of runs 47484291245 (SOLID), 47484291235 (BigQuery), 47485687264 (Holo Unity), 47485700063 (Holo Desktop); fix failures. One `gh` call per run, at most every 10 minutes.
2. `python Scripts/Providers/update_hyperdrive_matrix.py --latest` (many `gh` calls; run once, after the reruns).
3. Update MASTER_ROADMAP row 5 (done/total), CURRENT_STATUS and the matrix doc.
4. Land one verified batch on Development (guarded push); cherry-pick docs onto master.
