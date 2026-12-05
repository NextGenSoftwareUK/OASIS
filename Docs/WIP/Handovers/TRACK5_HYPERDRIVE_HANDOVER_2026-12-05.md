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

## Done (later on 5 December)

- SOLID, Holo Unity, Holo Desktop and Convex pass in CI. Holo conductors now run offline (memory transport, loopback bootstrap).
- BigQuery: the emulator (0.8.1) refuses the provider's MERGE save; moved to the hosted-only list in ACTIONS-FOR-DAVID.
- Matrix regenerated: 390/489 cells, 130 providers. MASTER_ROADMAP row 5 updated.
- Batch landed on Development (adadca9673); docs on master (a3cb51cd16).

## Remaining

- Hosted-only providers (16): need David's test accounts (ACTIONS-FOR-DAVID, track 5 entry).
- DuckDB save-acknowledgement regression: its own task (proposal task_0f23b226).
