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

## Update 2026-12-06
- Coverage run 47490892861 gave the first baseline: lines 40056/420423 (9.53%), branches 27031/237194 (11.40%); API.Core 41.7%, ONODE.Core 7.4%, STAR.WebAPI 2.0%, STAR.CLI.Lib 2.3%, STAR 6.5%, ONET 12.0%. Committed as `Scripts/CI/coverage-baseline.json` (bda52ba4). The next run on work/tess-coverage must pass the gate; then remove the `work/tess-coverage` push trigger from `coverage.yml` and land the branch on Development.
- Harness run 47483341137 failed only in the build job: the AWSS3 harness had the same shadowed provider name (names with a digit were missed by my earlier fix). Fixed in 00b9462c on work/harness-run; a new run starts from that push. Check it with one `gh run view`, fix failures, merge to Development, update the ledger and roadmap row 7.
- Biggest coverage gaps to raise next: ONODE.Core (30k lines, 7.4%), STAR.WebAPI (35k lines, 2.0%), API.Core remaining 58%.

## Update 2026-12-06 (later), Tess (Claude)

- Coverage gate passed (run 47643999332 on f898a495); the temporary work/tess-coverage trigger is removed. work/tess-coverage is merged into Development (efe6f317). Baseline: Scripts/CI/coverage-baseline.json.
- Harness run 47619915290: 133/154 applicable pass (ledger updated on Development and master). AWSS3 (MaxErrorRetry 0) and Cardano (diagnostic on timeout) fixed, rerun pending.
- New Core tests since the baseline: AdvancedAnalyticsEngine, StatsManager, helpers (Geo, Hash, Tag, HtmlColor, DID store, Token, tombstone evidence, memo, login budget, WIF, session identity). Not yet counted in the baseline; raise it with a workflow_dispatch update_baseline run.
- Privy unit tests: another agent added MapUserTests in the same project; both sets run (9 tests).
- Next: dispatch coverage with update_baseline, then ONODE.Core, STAR.WebAPI, API.Core gaps; EggsManager needs a real storage backend.
