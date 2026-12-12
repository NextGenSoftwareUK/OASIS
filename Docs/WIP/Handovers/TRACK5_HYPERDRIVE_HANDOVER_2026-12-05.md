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
- Matrix regenerated: 402/489 cells, 130 providers. MASTER_ROADMAP row 5 updated.
- Batch landed on Development (adadca9673); docs on master (a3cb51cd16).

## Remaining

- Hosted-only providers (16): need David's test accounts (ACTIONS-FOR-DAVID, track 5 entry).
- DuckDB regression fixed (cbf13903ad); CI passes; matrix now 402/489.

## Resume here: paused for a PC reboot, 7 December 2026 (Warp (Claude))

All work is committed and pushed. Nothing is merged. Start nothing until the Tech Lead says so.

| PR | Branch | State | Next |
|---|---|---|---|
| 562 | `work/warp-manifest` | Head `795b901e83`; gates and HyperDrive contracts 1015/1015 locally; CI queued | Check CI once; send the Tech Lead the SHA and results when green |
| 559 | `ci/queue-relief` | CI queued, no failures, merges cleanly | Fix anything red; measure the cache-hit minutes after merge |
| 564 | `work/warp-devicekeys` | Includes 562 | Merges after 562 |
| 566 | `work/warp-signup` | Includes 564; static gates pass | **Re-run the full Core unit tests** (the run was stopped for the reboot); tell the Tech Lead before merge |
| 567 | `work/warp-missing-avatar` | Pushed | Real-engine proof (1/163); Avalanche, BNB, Base, Moralis, Fantom-email lookups need rewriting |
| 558 | `work/warp-hd2` | Polkadot run 47762457443 queued | If green, update the matrix, open cells and roadmap |

Tech Lead confirmed both availability-check keys are `MongoDBOASIS` on dev, staging and production.

Full test run for 566: build `ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI` in Release first (11 tests load it), then
`dotnet test "OASIS Architecture/NextGenSoftware.OASIS.API.Core.UnitTests" --configuration Release`.

### After the reboot (Warp (Claude), 7 December 2026)

- 566: full Core unit tests 5780 passed, 4 skipped; sent to the Tech Lead. This commit lets CI run on the branch again.
- 559: Espresso fixed (`db371f8d0a`, 7/7 integration tests and harness). Its gitleaks failure is the commit-pin false positive that OASIS 568 allows.
- 558: Development merged; Polkadot proven, matrix 417/489.
- 552: Development merged; it carries the same Espresso test files as 559.
- 564: only the five shared failures and gitleaks; Tess, Atlas and 568 have them.

### Sign-up work (Warp (Claude), 7 December 2026)

- 564: head `d23689edf2`; real-SQLite tests for item transfer and karma added (4/4, and 4/4 fail without the fix).
- 574: the eight approved name-claim points built (Core `c36dc351ee`, OASIS `1ba0f88862`). MongoDB proof queued: run 47925887561.
- Combined Core batch `test/warp-core-batch`: runs 47923343017, 47923345264, 47923339079 queued.
- 571 (head `f16a446fb6`) and 566 CI queued; 566's MongoDB run is 47919057951.
- Pending: the security audit session goes first on `AvatarManager-Reset.cs` and `-Private.cs`; rebase when it sends its branch.
