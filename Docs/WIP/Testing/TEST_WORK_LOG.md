# Test work log (Tess (Claude), MASTER_ROADMAP track 7)

Progress is done/total from `TEST_COVERAGE_INVENTORY.md`. Newest entry first. Branch `work/tess-coverage`.

## Progress table (2026-12-06)

| Kind | Done/total |
|---|---|
| Unit test project | 284/308 |
| Integration test project | 207/308 |
| Test harness project | 202/308 |
| All three | 189/308 |

## 2026-12-06 - why the total went 309 -> 290 -> 308 (no work was lost)

- 309 was the first full inventory (all submodule trees read from the main repository store).
- 290 came from my regeneration after the Development merge: I pointed the scanner at the worktree's own `modules` directory,
  which holds only some submodules, so the STAR ODK, WEB6, OGEngineClient and ONODEManager components (19 rows) vanished from the count.
  No test project was removed; the denominator was wrong, so every "x/290" figure since 2026-12-06 had too few components.
- Fixed: scan with `C:/Source/OASIS/.git/modules`. The real total is 308: the 309 minus one docs scratch project
  (`Docs/WIP/Mongo-Test-Traffic/deployment-check`) that no longer exists. The scanner and renderer now live in `Scripts/Testing/` with a
  note about the directory, and an explicit map (`test-project-map.json`) credits tests that live in another project.

## 2026-12-06 - what was added

- Unit: Apollo.Server (2), EdgeReleaseInspector (5), OASIS.Contracts (5), ARC.Membrane (1) built and run locally.
- Integration and harness: Shared.Maps against the real public OSRM and Nominatim services (2 tests plus harness, run, passing);
  OracleObjectStorage (Warp's projects, integration run locally, 1/1; harness needs an OCI account, see ACTIONS-FOR-DAVID
  `TEST-HARNESS-ORACLE-OCI-2026-12-06`); HoloOASIS Desktop, Unity and Edge integration projects and Desktop and Unity harnesses built;
  they need the CI Holochain conductor. The Unity native-storage workflow and the Edge replay workflow now run the per-variant projects;
  the Desktop job stays on the shared project because its conformance step expects the canonical and Desktop tests together (minimum 4).
  Counted as built, not run, until the dispatched conductor run reports.
- Defect fixed: `PsyberManager` (ARC.Membrane) returned `true` from every drawing call with no renderer behind it. It now throws
  `NotSupportedException` naming the call; the harness exits 3 while not implemented. Nothing in the repo used it except its harness.
- CI: 13 new unit projects added to `coverage.yml`; `coverage.yml` dispatched with `update_baseline` (run 47674119759) so the new
  baseline can be committed from its artifact; Holo Unity native storage workflow dispatched (run 47674122903).
- Not changed: Edge.ONET.Runtime and Native EndPoint.Edge keep their tests in `Edge.Runtime.UnitTests` (now credited by the map).

## Open

- Commit the new coverage baseline from run 47674119759's artifact; check the Unity conductor run once.
- Integration and harness gaps still open: Identity Holonym/ProofOfHumanity/SelfProtocol (need a CI EVM engine), AI and Maps provider services
  (need accounts), Core, Storage KeyValueStorage, Tools and Scripts and WEB7-WEB10 (Warp).
