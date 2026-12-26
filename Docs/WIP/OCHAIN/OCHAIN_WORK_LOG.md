# OCHAIN work log (track 13, Olly (Claude))

Design: [OCHAIN_DESIGN.md](../../Devs/OCHAIN_DESIGN.md). Branch: `work/ochain` in the OASIS repo and in the Core submodule.

## Progress

| Item | Done/total |
|---|---|
| Stages complete and green in CI | 0/2 |
| Design points settled | 6/6 |
| Stage 1 parts written, not yet compiled (stamp, subtree roots and verify, proofs, replica repair, CQL proofs, API surfaces) | 6/6 |
| Stage 1 parts green in CI | 0/6 |
| Tech Lead's review gaps closed in the design and the code (threat model, healing, deletion, hourly lookup) | 4/4 |
| Stage 2 parts built (batches, chain writers, schedule, API surfaces) | 0/4 |

## Open items

- Nothing has been compiled or run yet.
- No save timings yet. The harness prints them in CI.
- Overlap with open pull requests, one or a few lines each: `MongoDBOASIS.Activation.cs` (PRs 727 and 730), `HolonRepository.Part2.cs`, `HolonRepository.Import.cs` and `MongoNativeRecordWriter.cs` (PR 727).
- PocketBase and ScyllaDB delete with a native flag and do not store a new stamp with it, so a deletion they made is reported as a mismatch.
- SQLite's own soft-delete branch does not stamp. Nothing calls it: the provider always deletes for good there, and Core's soft delete is an ordinary save.
- The live Railway DNA has no `OASIS.OChain` section. The defaults (off) apply until it is added.

## Entries

- **23 December 2026.** Took over the track. Settled the six design points and revised the design. Two changes from the 16 December version: a save writes only its own stamp and never its ancestors, and the hash leaves out version numbers and dates because many providers reassign them after Core has prepared the save.
- **23 December 2026.** Pushed the stamp, verification, proofs, replica repair, DNA settings, harness and CI workflow (`bb0aad9bf1`). Its CI run was still queued when last checked, so nothing was confirmed.
- **23 December 2026.** Closed the Tech Lead's four gaps. A table says what each layer detects. Deletes are stamped, by Core or by the provider that marks the record. A lost stamp is `Suspect`. Replicas that differ are a `Conflict` and are never healed. The hourly lookup has a partial MongoDB index, with a test that reads the query plan. Added the endpoints, gRPC, GraphQL, Postman, npm SDK (29 of 29 tests pass, with the coverage test pointed at these controllers), 2 MCP tools, STAR CLI commands and docs. The API surface check reports no gaps. The C# is not compiled yet.
