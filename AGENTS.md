# OASIS — notes for AI / Cursor agents

## Owner actions — one David list

Every agent/session must add actions requiring David's accounts, access, devices,
approval, funding or decisions to `Docs/WIP/Release and Status/ACTIONS-FOR-DAVID.md`
in its assigned worktree before asking him, or in the same turn. Include context,
concrete steps, reason, status/date and links; never secrets. Update the existing
entry on his answer or verified completion. Preserve deferred/declined decisions,
do not re-ask or create competing lists, and keep engineering/tool failures as
agent-owned work. Preserve other agents' entries and integrate named doc changes
through the normal branch workflow.

## Agent names: Claude or GPT (David, 4 December 2026)

Every agent has a name plus its maker, so anyone can see who did what. Use "<Name> (Claude)" or "<Name> (GPT)" in claim rows and claim commits (for example `claim: <item> - Cosmo (Claude) [skip ci]`), work-log and ledger entries, handover notes, ACTIONS-FOR-DAVID entries, and commit messages where an agent is named. Session titles use the plain name (they are all Claude sessions).

| Name | Maker | Work |
|---|---|---|
| Cosmo | Claude | COSMIC extensions and phase 2 native CQL on every provider (tracks 2, 3) |
| Warp | Claude | HyperDrive failover, replication and load balancing (track 5) |
| Atlas | Claude | Provider completeness (track 6) |
| Tess | Claude | TestHarness full pass (track 7) |
| OPORTAL session | Claude | OPORTAL portal, breadth first (taken over from Mike (GPT)) |
| Mira | GPT | Import and virtual mapping on every provider (track 4) |
| WEB4 sandbox session | Claude | WEB4 CQL sandbox on every provider (track 9; taken over from Sandy (GPT)) |
| WEB6 sandbox session | Claude | WEB6 sandbox, every action on every screen end to end (track 10; taken over from Sage (GPT), who signed first claims as Nova) |
| Lumen | GPT | STARNET store, every action on every screen end to end (track 11) |
| Gaia | GPT | Our World app and website, every action on every screen end to end (track 12) |
| Olly (Claude) | Claude | OCHAIN, the OASIS holon chain: hash-chain and anchoring (track 13); taken over from Olly (GPT) on 23 December, before any work had started |
| Pixel | Claude | OPORTAL popup layout system, layout tests and review gallery |
| Lumen | GPT | STARNET store end-to-end audit and verification (track 11) |

The Tech Lead (Claude) coordinates. A new agent gets a name and is added to this table.

## GPT agents never stop for a blocker (David, 16 December 2026)

A blocked item is never a reason to stop. Log the blocker in one line under Blockers in `Docs/WIP/Handovers/GPT/TECH_LEAD_BOARD.md` (date, name, item, what blocks it, what you moved on to) and carry on with your next item at once. Never wait for an answer, never ask David in chat, and never stop a work cycle while any unblocked item remains on your track. Only things that truly need David (his account, money, a secret, an approval) count as blockers; anything an engineer could solve, solve yourself, including fixes in other areas. Read the Instructions section of that board only when you start or resume work (when David starts you or tells you to carry on), and at most once every 2 hours during a long run; never on every reply or every turn.

## Where provider work runs: CI first, Docker only (David, 5 December 2026)

Keep David's Windows host clean. Provider dependencies filled and slowed his previous laptops.

- **Local OASIS builds and unit tests are fine** (dotnet build/test of OASIS projects, npm builds of the SDKs and sites); this rule is about provider engines and their dependencies.
- **Heavy end-to-end provider tests run in GitHub Actions** against real engines (the existing real-engine workflows), not on the PC. Locally, edit and compile; push to your branch and let CI run databases, chain nodes and SDK toolchains on throwaway runners. CI runs on real engines are the accepted evidence.
- **Never install a database, chain node, emulator or provider SDK toolchain on Windows** (no Cassandra, Neo4j, Postgres, EVM or Solana nodes, Java or Rust toolchains for one provider). Docker is a last resort: use it only when CI is blocked (runner backlog, API limit, an outage) and you would otherwise sit idle. Then run the engine as a container, labelled with your name, and stop and remove it with its volumes when the test is done (`docker rm -f`, `docker volume rm`).
- **Docker stays capped.** Check `docker system df` before pulling large images; run `docker system prune -f` (only your own stopped containers and dangling images) after a batch. Never prune other agents' running containers or named volumes.
- **Shared toolchains only:** the .NET SDK, Node and Python installed once are fine; per-provider toolchains go in containers or CI.
- **One worktree only, never create another** (David, 1 January 2027): each session uses the one worktree it already has and switches branches inside it. No `git worktree add`, extra clone or copied folder for any reason; bin/obj and test outputs deleted after each batch (see "Clean up after yourself").
- If a test truly cannot run in CI or Docker, log why in your work log and keep its footprint temporary.

## Every project has unit, integration and harness tests (David, 5 December 2026)

Standard OASIS policy for every project, provider and component, Claude and GPT agents alike:

- **Three test projects each:** `<Project>.UnitTests`, `<Project>.IntegrationTests` and `<Project>.TestHarness`, next to the
  project (providers: in their category's `TestProjects` folder). Add every new test project to `The OASIS.sln`.
- **Real tests only:** unit tests exercise real code paths; integration tests and harnesses run against real engines in CI or
  Docker (see "Where provider work runs"), never mocks of shipping providers, and never tests that skip or pass silently when a
  backend or setting is missing. Mark something not applicable only with an official doc citation.
- **New code ships with its tests** in the same change. A new project without all three is incomplete.
- **Coverage goes to 100%:** CI measures line and branch coverage with coverlet and publishes a per-project report; a change
  that lowers coverage fails. Raise coverage when you touch code, Core and ONODE first.
- **Progress:** `Docs/WIP/Testing/TEST_COVERAGE_INVENTORY.md` holds the done/total for each kind and the per-project table;
  keep it current when you add or remove a test project.

## Clean up after yourself — every agent (David, 4 December 2026)

Disk space on David's PC is shared by every Claude session, GPT agent and subagent. Each agent cleans up its own mess as it goes, not only at the end:

- After each build or test batch, delete the bin/obj, publish output, TestResults copies and generated files you created (never tracked files: no blind `git clean -X`).
- Stop and remove your Docker containers, volumes and images when the test that needed them is done; remove disposable test databases.
- Remove worktrees and branches you created as soon as their work has landed. Never touch other agents' worktrees, branches, containers or files.
- Delete downloads, archives and scratch files; run `dotnet nuget locals http-cache --clear` when disk is low.
- Check free space (`df -h /c`) before a large build. Under 15 GB, clean up first; under 8 GB, stop building and clean up.
- In your work log and final report, say what you cleaned up and anything you left in place and why.

## Only three databases: store data in holons through the managers (RED LINE, David, 14 December 2026)

**RED LINE: all data is holons.** No feature, service or agent stores data any other way: no raw MongoDB collections, no direct database clients, no side tables, not even inside the three databases. Holons and their metadata, through the managers and the Data API, support transactions, unique claims and atomic revision-checked updates (for example HolonManager.UpdateSystemRecordAsync). If a capability seems missing, find it in Core first; if it is truly missing, add it to Core properly. Never bypass holons, and never call a bypass a necessary exception.

OASIS uses exactly three MongoDB databases: `OASISAPI_DEV`, `OASISAPI_STAGING` and `OASISAPI_LIVE`, one per environment, named only by `DBName` in that environment's DNA. The public WEB4 sandbox's `OASISAPI_SANDBOX` is the one approved exception. Never create another database, and never hardcode a database name in code (`GetDatabase("oasis_...")`, separate connection strings, per-feature or per-service databases). Gardens, places, OLAND, subscription accounting and the per-WEB outboxes broke this rule and are being moved back.

Everything built on OASIS (Our World, OLAND, games, apps, billing) is built on WEB4 and WEB5 and stores its data the way the rest of the code does: as holons and their metadata, saved and loaded through the existing managers (HolonManager, AvatarManager and so on) and the Data API, so HyperDrive replication, CQL, providers and permissions all apply. Before adding any storage, read how the existing managers store comparable data and follow that. Do not write a direct MongoDB client, collection or database for a feature.

Any exception needs David's explicit approval with a very good reason, recorded here.

**Highly transient data (David, 23 December 2026).** Data that changes constantly and whose old values are no use to anyone (caches, heartbeats, presence, live counters) either is not stored as a holon, or is a holon that keeps only its current version.

- **Safe to lose:** keep it in memory and do not store it.
- **Must survive a restart or be shared between nodes:** use a holon with version history switched off (`oasis_revision_history`), and an expiry where it has one.
- **Save the durable result as a holon,** in batches where possible. For example, billing counts requests in memory and saves each settled block.
- **Normal holons keep every version,** with no limit. Do not delete old versions without David's approval.
- This does not allow raw collections, side tables or another database. Those still need David's approval, recorded here.

## Lean and efficient by design: holons, code, data and cost (design principle, David, 21 December 2026)

Every holon costs storage, replication and money on every provider it is copied to, so OASIS uses as few holons as the design allows.

- **Data about one thing lives on that thing.** Store a value as a property or metadata on the holon it describes (for example linked sign-in accounts in the avatar's metadata) rather than in a separate holon, unless it truly needs its own lifecycle, permissions or independent queries.
- **Uniqueness and locking use short-lived holons.** To guarantee a key belongs to only one owner, take a temporary claim holon before the save, then remove it as soon as the save succeeds or fails, with an expiry so a crash never leaves it held. Never keep a permanent holon only to hold a lock.
- **No duplicate, cache, index or log holons** when the data can be derived, queried from existing holons, or kept in metadata. Prune or expire anything transient.
- **New holon types need a reason.** A design that adds a holon type says why metadata on an existing holon will not do. Reviewers check this.

**Efficiency is a design principle across all of OASIS, not only holons (David, 21 December 2026).** Code smarter, never lazier:

- **Do less work.** No repeated loads of the same holon in one request, no N+1 provider calls, no loading whole objects or collections to read one field, and no polling where an event or notification exists.
- **Move less data.** Query and project only the fields needed, page large results, and filter in the provider (native query or CQL) rather than in memory.
- **Store and replicate less.** No redundant copies, oversized metadata or unbounded logs. Everything transient expires.
- **Spend less.** Fewer CI runs, Railway builds and API calls (batch pushes, no duplicate dry runs), and services that idle and sleep.
- **Measure it.** Performance-sensitive changes carry a before/after number (a benchmark, query count or payload size), and a regression in one is a defect.
- **Reviews check it.** An inefficient design is a defect to fix, the same as a bug.

This sits alongside the holons-only RED LINE above: all data is holons, and as few of them as possible.

## All scripts live in the OASIS repo's Scripts folder (GOLDEN RULE, David, 14 December 2026)

Every script for OASIS (build, deploy, release, DNA and secret rotation, Railway, test hosts, migrations, maintenance) lives in the OASIS repo under `Scripts/`, in the subfolder for its area (for example `Scripts/DnaSync`, `Scripts/Sandbox`, `Scripts/TestHosts`). Never put scripts in OASISDocs or other docs repos, scratch or temp folders, work logs, or one-off locations. Before writing a script, look in `Scripts/` for an existing one to extend. Scripts never contain secrets: they read them from the environment, the DNA or hidden input.

## Every UI is proven in a real browser on three sizes and three engines (David, 15 December 2026)

Every website, portal, sandbox and app UI (OPORTAL, the WEB4, WEB6 and HoloNET sandboxes, STARNET, OChat and any other) has Playwright end-to-end tests that exercise every action on every screen against the real backend, and run in CI. Each test project runs at three sizes: desktop (1440x900), tablet (iPad) and phone (Pixel 7), on three engines: Chromium, Firefox and WebKit. Check that busy indicators and stage messages appear and buttons are disabled while an action waits. Take a screenshot of each screen at each size and engine and publish them as one review gallery (a single HTML page with a grid per screen, linked from the CI run and the work log), so a person reviews one link and never takes phone screenshots by hand. Also fail the test on layout faults a machine can see: horizontal scrolling, text or buttons cut off or overlapping, touch targets smaller than 44 px, missing busy indicators, accessibility violations (axe), and cramped spacing: fail when two interactive elements are closer than 8 px, when a button, input or card has less than 12 px of padding, when body text is under 16 px on phone, or when a line of text has a line height under 1.4. Take all spacing from one shared scale (4, 8, 12, 16, 24, 32, 48 px) defined once as design tokens, never as one-off pixel values. Keep approved screenshots as baselines (toHaveScreenshot) so an unintended visual change fails CI. Test payments, email and wallets only in the provider's test mode with test accounts; never real money. Order of work (David, 16 December 2026), breadth first: (1) every action on every screen works end to end against the real backend, on one browser and one size; (2) then general UI/UX (layout, spacing, busy indicators, accessibility); (3) then the desktop, tablet and phone sizes; (4) finally the cross-browser runs on Firefox and WebKit. Finish each stage across the whole UI before starting the next. A screen counts as fully done only after all four. Where things live, each in exactly one place with no copies: tests in the UI's own repo under tests/e2e; approved baseline screenshots beside them in tests/e2e/__screenshots__; the review gallery in the same repo at tests/e2e/gallery/, overwritten by each approved run (git history keeps earlier versions, so no dated copies) and linked from the work log, so everything for one UI lives in that UI's repo, and its row in Docs/WIP/Testing/UI_GALLERIES.md (the one index page that links every gallery) is updated with the link, date and screens done/total; CI artifacts hold only debugging output from failed runs (traces, videos, failure screenshots, axe reports), kept 30 days and never committed. Never put screenshots in chat or send them by hand. A UI without these tests is incomplete.

## Root cause only — no hacks, fallbacks, or workarounds (all code)

Applies to **every change** in this repo — C#, C++, ZScript, HTTP/API, DB, scripts — not only packaging.

**Do not** paper over bugs with parallel code paths: legacy API “if new fails,” silent `catch`, duplicate “safety” updates, un-spec’d retries, or optional `dlsym` for symbols that are part of the shipped contract. That hides **broken invariants** and makes behaviour depend on which path ran.

**Do** identify the **one invariant** that should hold, fix **the layer that broke it** (await ordering, cache invalidation, correct id persisted, deploy artifact match), use **`OASISResult<T>`** / real errors, and add **tests or build checks** where they lock the invariant in.

**Deploy / native:** missing `star_api_*` symbol → rebuild STARAPIClient, run full `BUILD_ODOOM.sh`, verify exports in scripts — see **`OASIS Omniverse/Docs/ODOOM_UZDoom_Build_Sync.md`**.

Full policy (code patterns + build): **`Docs/Devs/AGENT_Root_Cause_No_Fallbacks.md`**. Read it before adding shims or “fallbacks.”

## If the chat “crashed” or context was truncated

Resume from **files in git**, not from chat history. Read:

| Topic | Doc / entry point |
|--------|-------------------|
| **Root cause vs hacks / fallbacks** (policy for agents) | `Docs/Devs/AGENT_Root_Cause_No_Fallbacks.md` |
| **API versions WEB4-WEB10** (one `advance_api_versions` switch in the global release) | `Docs/Devs/GLOBAL_RELEASE_AUTOMATION.md` |
| **Long-running agent work** (one worktree only, model/effort, cost) | `Docs/Devs/AGENT_Long_Running_Work_Guide.md` |
| STAR CLI shell / `--non-interactive` / `--json` | `Docs/Devs/STAR_CLI_NonInteractive.md` |
| STAR CLI hub (users & devs, Light/templating, STARNET, AI/MCP) | `Docs/Devs/STAR_CLI_Comprehensive_Guide.md` |
| **Session handoff** (what’s done, what’s next, file map) | `Docs/Devs/STAR_CLI_SessionHandoff.md` |
| **ODOOM quest list + STAR** (CVars, scroll, do-not-break invariants) | `OASIS Omniverse/Docs/ODOOM_Quest_List_STAR.md` |
| **ODOOM vs UZDoom** (why HUD/timer/toggle edits seem ignored; copy step) | `OASIS Omniverse/Docs/ODOOM_UZDoom_Build_Sync.md` |
| **`star_api.so` / `star_api.h` drift** (undefined symbol at launch; fix deploy, not game shims) | `OASIS Omniverse/Docs/ODOOM_UZDoom_Build_Sync.md` (heading: STAR native library must match star_api.h) |
| **STAR `star_transport` remote vs native** (size, AOT, BootLoader, split-build recommendation) | `OASIS Omniverse/Docs/STAR_API_Native_Transport_Architecture.md` |
| **STAR Quest system** (WEB5 API, STARAPIClient, `star_api_*`, game hooks) | `OASIS Omniverse/Docs/STAR_Quest_System_Developer_Guide.md` |
| **OQuake / ODOOM STAR user guide** (beam-in, inventory, quest keys) | `OASIS Omniverse/Docs/STAR_Games_User_Guide.md` |

For a **new chat**, paste: goal + “see `Docs/Devs/STAR_CLI_SessionHandoff.md`”.

## Conventions (this repo)

- **Doc locations:** transient documents — progress reports, audits, session handoffs, status/completeness reports, evidence logs — go in `Docs/WIP/`. Only official, lasting docs (guides, policies, architecture, process runbooks) belong in the `Docs` root or `Docs/Devs`.

- Commit ongoing work on the agreed task branch, not directly on `Development`. Batch verified merges/pushes to `Development` once or twice daily rather than pushing every small commit: each dev push triggers Railway builds and frequent pushes can create hundreds of queued deployments. For COSMIC/CQL and HyperDrive provider coordination, review Development and the HyperDrive provider branch every 30 minutes and integrate any verified, non-overlapping batch. This exception does not authorize unverified deployment or empty pushes. Do not wait for the entire provider programme to finish or allow task branches to diverge unchecked. Fetch and inspect current shared branch/submodule state first, preserve concurrent contributors' changes, and integrate only the scoped batch with its verification evidence and documented remaining gaps. Incomplete or unverified changes must not be swept into a deployment merely to synchronize branches. Coordinate branch switches in shared checkouts; never force-push shared branches or create another worktree/environment just for this workflow.
- **Releases to master promote a snapshot, not `Development`.** Other agents push to `Development` continuously, so cut `release/YYYY-MM-DD` from one chosen commit, tag it `release-YYYY-MM-DD`, and run **Promote Development to master** with `source_ref=release/YYYY-MM-DD`. Fix blockers on the release branch, merge it back afterwards, never move it. Procedure: `Docs/Devs/DEVELOPMENT_TO_MASTER_PROMOTION.md` (section "Release branch snapshot").
- Reuse the existing task worktree and one reusable provider-test environment. Do not create repeated fresh worktrees, runtime installs or per-run database copies. No exceptions: never create another worktree, clone or copied folder (David, 1 January 2027). Subagents work in their parent session's worktree.
- COSMIC ORM / CQL / HyperDrive uses one feature branch, `work/cosmic-cql-ton-public`. Use that branch for implementation, fixes, and handoffs. Integrate scoped, verified batches into `Development` as needed to verify the live WEB4 sandbox, at most once an hour under normal conditions. Critical fixes may go sooner. This supersedes the general integration cadence above for COSMIC work. Confirm the deployed revision and run the relevant sandbox checks before recording live acceptance.
- Cache pinned runtime executables once; retain compact test reports, but remove disposable test databases and generated outputs after owned processes stop. Validate exact cleanup paths before removal. Never delete source, credentials, user databases or unrelated environments.
- Bound .NET build/test workers with `/m:2 /nr:false /p:UseSharedCompilation=false` unless a measured requirement warrants more. Avoid retaining dozens of idle MSBuild nodes and inflating the Windows pagefile. Shut down owned idle build servers only after confirming no active build/test operation.
- Serialize producer/consumer builds that share Core, Shared or provider outputs with `Scripts/TestHosts/Invoke-WithProviderBuildLease.ps1 -Owner <task-label> -Operation { ... }`. Wrap an entire reusable provider runner or one build batch once; never nest leases. Acquire before touching shared build outputs. A busy lease must stop the operation; do not bypass it with manual DLL copies or another build path. Cross-session messages and process scans are not mutual exclusion. Tests using already-frozen private outputs with `--no-build` may run separately when no other operation mutates those outputs. Verify the lease contract with `Scripts/TestHosts/Test-ProviderBuildLease.ps1`.

- Prefer **real implementations**; avoid TODOs/placeholders for shipping paths.
- **No workaround-first coding** — see `Docs/Devs/AGENT_Root_Cause_No_Fallbacks.md` (section A: general code).
- OASIS APIs often use **`OASISResult<T>`** — keep that pattern for new surface area.
- **NextGenSoftware-Libraries** lives as a **sibling** of this repo (e.g. `../NextGenSoftware-Libraries`), not under `OASIS/external-libs`.

## COSMIC breadth-first delivery (David, 20 November 2026)

Deliver feature breadth before exhaustive depth. Current order: (1) functional EF/NHibernate feature parity, starting with MongoDB/SQLite/Neo4j and shared Core implementations; (2) complete SQL/CQL text and WEB6 Ask Your Data user flows; (3) full/virtual/hybrid Holon workflows; then expanded edge coverage, optimisation and hardening. Preserve the complete provider roadmap and existing provider priorities.

Work in cohesive batches across shared Core and real shipping providers. Use representative end-to-end checks for the newly changed feature/provider paths. Do not multiply scalar variants, edge-case matrices, benchmarks or soak runs while major feature families remain unimplemented. Preserve accepted evidence; rerun only changed behavior, failures or required repository checks. Fix real build and functional blockers promptly.

Keep builds, caller permissions, source/data preservation, acknowledged writes, isolated tests and required CI/deployment gates. Defer nonessential performance tuning and hardening; address serious regressions immediately. Report implementation, representative functional verification and hardened coverage separately. Do not mark full parity or deployment acceptance merely from source presence or a smoke test. Publish usable demo slices as they become available instead of waiting for the whole programme. Follow the existing single-branch, coordination, cleanup and rollout rules.


SQL-like and AI query engines are backend-owned: implement parser and prompt changes in `ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Cql/Text/cql-text.js` and `cql-ask.js`, executed by the WEB4 API. The browser calls `POST /api/data/query-cql/sql` and `/api/data/query-cql/ask`; do not update or restore engine copies in Web4Site. Preserve the existing typed-query authorization, usage admission and native-provider execution when expanding either text endpoint.

## Railway WEB4-WEB10 dependency policy

- `Docker/oasis-dependency-versions.env` is the single source of deployed dependency SHAs. Never duplicate commit pins in individual WEB4-WEB10 Dockerfiles or clone moving branch tips.
- When advancing a deployed private submodule, update its parent gitlink and manifest value together, then run `python3 Scripts/validate_railway_dependency_manifest.py --require-gitlinks` and publish the affected services.
- CI enforces Dockerfile usage and exact manifest/gitlink equality on both deployment branches, `Development` and `master`. The legacy parent `main` branch has no WEB4-WEB10 Dockerfiles, so this policy is not applicable there.
- **Railway builds the manifest pins, NOT the parent gitlinks.** Moving a submodule gitlink alone ships nothing: Railway keeps building the old source until `OASIS_*_COMMIT` in the manifest moves too. Always run `python3 Scripts/sync_railway_dependency_manifest.py` after advancing a gitlink and commit both together.
- Safety nets (do not rely on them instead of the step above): `.github/workflows/sync-railway-pins.yml` commits corrected pins after a push to `Development`/`master`, and `.githooks/pre-push` refuses a push whose pins differ from the gitlinks. Enable the hook once per clone (and in any agent or worktree checkout you push from) with `git config core.hooksPath .githooks`.
- Full workflow: `Docs/Devs/RAILWAY_DEPENDENCY_PINS.md`.
- Development-to-production release sequence: `Docs/Devs/DEVELOPMENT_TO_MASTER_PROMOTION.md`.
- Stale branch cleanup (parent + submodules): `Scripts/branch_cleanup.sh` (dry run by default), process in `Docs/Devs/BRANCH_CLEANUP_RUNBOOK.md`.
- Normal developer release checklist: `Docs/Devs/MERGE_DEVELOPMENT_TO_MASTER_QUICK_START.md`.

## High-churn STAR CLI paths

- `STAR ODK/NextGenSoftware.OASIS.STAR.CLI/Program.cs` — command router (very large).
- `STAR ODK/NextGenSoftware.OASIS.STAR.CLI/StarCliInvocation.cs` — global flags.
- `STAR ODK/NextGenSoftware.OASIS.STAR.CLI/StarCliShellOutput.cs` — JSON/errors.
- `STAR ODK/NextGenSoftware.OASIS.STAR.CLI/StarCliStarnetNonInteractiveGuard.cs` — argv checks before `ShowSubCommandAsync` predicates.
- `STAR ODK/NextGenSoftware.OASIS.STAR.CLI.Lib/StarnetUiScriptedCreateCli.cs` — generic argv → `CustomCreateParams` for scripted create; `StarCliNonInteractiveCreateKeys.cs` + `STARNETUIBase.CreateAsync` consume it. Prefer extending these over per-holon `Program.cs` forks (see `Docs/Devs/STAR_CLI_NonInteractive.md` § Generic design).
- `STAR ODK/NextGenSoftware.OASIS.STAR.CLI.Lib/STARNETUIBase.cs` — wizards / `GetConfirmation` (non-interactive work often lands here).
- Shared prompts: `NextGenSoftware-Libraries/NextGenSoftware.CLI.Engine/CLIEngine.cs` (`NonInteractive`, `AssumeYes`, etc.).

### Building from a fresh checkout

Core is **not** a NuGet package: `OASIS Architecture/NextGenSoftware.OASIS.API.Core`, `ONODE/NextGenSoftware.OASIS.API.ONODE.Core` and `HoloNET-ORM` are git submodules, and the WEB4 projects reference their source. A checkout without them fails restore with NU1605/NU1202 errors that look like a package problem. Before building run:

```bash
git submodule update --init "OASIS Architecture/NextGenSoftware.OASIS.API.Core" "ONODE/NextGenSoftware.OASIS.API.ONODE.Core" "HoloNET-ORM"
```

Then, for example, `dotnet test ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests --filter "FullyQualifiedName~Subscription" -m:2 -nr:false -p:UseSharedCompilation=false`. In Git Bash write MSBuild switches with a dash (`-m:2`), because `/m:2` is rewritten into a path. The unit test project can contain compile errors from other in-flight work; check `git log` for the failing file before assuming your change broke it.

## Shared MongoDB Atlas test isolation — owner instruction 2026-11-18

The OASIS shared Atlas cluster used by dev, staging and production is not a test backend. Do not run provider tests, benchmarks, stress/soak loops, replication/sync tests or diagnostic polling against it. Reuse isolated local/CI Mongo containers (real-provider acceptance) or unit-test in-memory substitutes; never substitute mocks for shipping provider implementations. A separate throwaway Atlas project requires its own explicitly identified disposable configuration.

Any exceptional shared-cluster test must be announced to David before it starts, with an explicit small operation bound, pauses between calls and capped retries. Client HTTP timeouts do not bound server-side operations or cancel background work. Do not infer permission from access to deployed credentials. Never copy secrets into source/evidence. Preserve blocked replication deliveries, including535/543; do not replay, clear, reauthorize or advance them to reduce load. Operational worker pauses must be explicit and preserve durable queues. Read Docs/WIP/HyperDrive-Providers/SHARED_MONGO_STANDDOWN_2026-11-18.md before resuming shared diagnostics.

## Keep every API surface in sync (required)

Whenever you add, change or remove an endpoint, operation or tool in any OASIS API (WEB4 to WEB10, STAR/WEB5, ONODE/ONET, REST, gRPC or GraphQL), update every surface that exposes or documents it in the same piece of work. They must never be stale:

- REST controllers, gRPC services and protos, GraphQL schema and resolvers, kept consistent with each other.
- The npm SDKs (`@oasisomniverse/web4-api` to `web10-api`): methods, `.d.ts` types, docs and tests.
- MCP tools (`@oasisomniverse/mcp-server` and the WEB6 MCP tool catalogue).
- Postman collections (`Scripts/generate_web4_full_postman.py`; the STAR `generate_postman_collection.py`).
- Docs: `Docs/Devs/API Documentation`, the OASISDocsWebsite REST reference and SDK pages, the OASISLearnWebsite tutorials that use the endpoint, and the STAR CLI if it wraps the endpoint.

List every surface you updated in your final report.

## Testing MongoDB — owner instruction 2026-12-28

Test MongoDB on a real local or CI engine. Before a change to the Mongo provider or CQL read path goes live, it must run on
the dev deployment, with no Mongo errors in the dev logs. After the live deploy, check the live logs for Mongo errors too.

David dropped the separate Atlas smoke test and its `ATLAS_SMOKE_MONGODB_URI` secret on 28 December 2026. This replaces his
instruction of 29 November, and there is no longer any standing exception to the shared Atlas isolation rule above. Don't ask
for the secret, and don't hold a merge or a deploy for that test.

## Every UI shows what it is doing while it waits (required)

Applies to every website, sandbox, portal, app and CLI.

- Any action that can take more than about a second shows a busy indicator (spinner or progress bar) straight away, and disables the button so it isn't pressed twice.
- Show a status message for each real stage, not one generic "Loading...". For example: "Waking the service...", "Starting the Holochain conductor...", "Saving...", "Loading...", "Done".
- Drive the stages from the real state where possible (a status endpoint or progress events), not timers that guess.
- Where a first call can be slow (a sleeping service, a cold conductor or engine), say so up front with the expected wait and why.
- A long wait never fails silently: show elapsed time, keep the client timeout longer than the real worst case, and on failure show a clear error with a retry.
- New UI ships with this in the same piece of work. Existing UI without it is a defect: fix it.
