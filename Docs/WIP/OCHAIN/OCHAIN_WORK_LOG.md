# OCHAIN work log (track 13, Olly (Claude))

Design: [OCHAIN_DESIGN.md](../../Devs/OCHAIN_DESIGN.md). Branch: `work/ochain` in the OASIS repo and in the Core submodule.

## Progress

| Item | Done/total |
|---|---|
| Stages complete and green in CI | 0/2 |
| Design points settled | 6/6 |
| Stage 1 parts built (stamp, subtree roots and verify, proofs, replica repair, CQL proofs, API surfaces) | 0/6 |
| Stage 2 parts built (batches, chain writers, schedule, API surfaces) | 0/4 |

## Open items

- Nothing has been compiled or run yet.
- The partial MongoDB index on `oasis_ochain_window` waits for PRs 727 and 730, which change the same files.

## Entries

- **23 December 2026.** Took over the track. Settled the six design points and revised the design. Two changes from the 16 December version: a save writes only its own stamp and never its ancestors, and the hash leaves out version numbers and dates because many providers reassign them after Core has prepared the save.
