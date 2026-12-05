# Tess (Claude): test policy and harness work, hold at 96% weekly usage (2026-12-05)

Stopped on the Tech Lead's hold; nothing in progress. Resume after the reset (6 December, 14:59 UTC).

## Branch work/tess-coverage (pushed, not yet on Development)
- Coverage: `.github/workflows/coverage.yml` (coverlet per-project table artifact plus a no-drop gate), `Scripts/CI/coverage_summary.py` with tests. The first run on this branch (queued behind the runner backlog) produces `coverage-baseline.json`: commit it from the artifact, then remove the `work/tess-coverage` push trigger and land the branch on Development.
- New unit test projects (all pass locally, in "The OASIS.sln" and the coverage run where non-provider): Web7/8/9/10.Core, HyperDrive.Synchronization, ONET, and the ENSOffchain, Privy and zkPass providers. ENSOffchain, Privy, Web10 SourceManager gained an injectable base address or manager (defaults unchanged).
- Inventory `Docs/WIP/Testing/TEST_COVERAGE_INVENTORY.md`: unit 216/309. Next gaps: OASIS Architecture (Contracts, Edge.NearbySync.Ble, Edge.ONET.Runtime), STAR (DNA, WebUI), WEB6 (MCP Server, WebAPI), WEB7-WEB10 WebAPI, then integration and harness projects.

## Branch work/harness-run (pushed)
- 2ea34be3 fixes compile errors in 13 of the 15 new harnesses (a literal `$3` in project references; shadowed provider names). NATSJetStream and DenoDeploy pass locally. Harness run 47483341137 is queued; when it reports, fix failures, merge into Development, then update the ledger, MASTER_ROADMAP row 7 and the resume point (Development and master). The PLAN reason in the ledger is stale: David says PLAN is fine as it is.

## Local setup left in place (shared, reusable)
- Junctions `C:\Source\OASIS\.claude\worktrees\holochain-client-csharp` and `...\NextGenSoftware-Libraries` point at the `C:\Source` clones so worktree builds resolve sibling projects. No containers, images or build output left.
