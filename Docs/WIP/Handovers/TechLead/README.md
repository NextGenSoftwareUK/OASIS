# Tech Lead handover: rebuild the whole setup on a new PC

Start a new Claude Code session in `C:\Source\OASIS2` (Opus) and tell it:

> You are the Tech Lead. Read `Docs/WIP/Handovers/TechLead/README.md` and rebuild the setup exactly as described.

## 1. What the new Tech Lead session does first

1. **Global rules:** copy `claude-config/CLAUDE.md` to `C:\Users\David\.claude\CLAUDE.md`, unless one is already there; if so, merge them.
2. **Memory:** copy `claude-config/memory/*.md` to the project memory folder (`C:\Users\David\.claude\projects\<project-folder>\memory\`, where the folder name comes from the session's working directory, for example `C--Source`).
3. **Scheduled tasks:** recreate both tasks with the scheduled-tasks tool (`create_scheduled_task`), using each `SKILL.md` in `claude-config/scheduled-tasks/` as the prompt:
   - `tech-lead-team-keeper`: every 30 minutes
   - `session-keeper`: every 20 minutes
   Session ids in them belong to the old PC. After step 4, replace them with the new sessions' ids.
4. **Team sessions:** start one session per track (`start_session`, fresh, Sonnet unless the item is very hard). Give each the brief below, plus its handover note.
5. **Railway:** run `railway login` (David does this; the token is never stored in the repo). The IDs are in memory `railway-direct-deploy.md` and `cosmic-all-providers-goal.md`.
6. **Usage cap:** keep the 80% weekly hold in both tasks unless David changes it.

## 2. Team sessions to recreate

Each dev has a name, with its track in brackets in the session title, for example "Cosmo (Claude, COSMIC: phase 2 CQL/mapping on every provider)". The GPT agents are Mike (GPT, OPORTAL), Mira (GPT, import and mapping) and Sandy (GPT, WEB4 sandbox). The full list is in AGENTS.md, "Agent names"; see `../GPT/GPT_AGENT_PROMPTS.md`. Mike, Mira and Sandy are running (OPORTAL is the top priority). Tracks 4 and 9 were transferred to Mira (GPT) and Sandy (GPT) on 5 December 2026; Cosmo keeps tracks 2 and 3.

| Session | Track in `Docs/MASTER_ROADMAP.md` | Resume from |
|---|---|---|
| Cosmo (Claude, COSMIC) | 1–4 and 9 (extensions, phase 2 native CQL and mapping on every provider, WEB4 sandbox) | `../cosmic-phase2-handover-2026-12-02.md` (60/248, next: Garnet) |
| Warp (Claude, HyperDrive) | 5 (failover, replication, load balancing on every provider) | `../hyperdrive-handover-2026-11-30.md`, `Docs/WIP/HyperDrive-Providers/CURRENT_STATUS.md` (279/489) |
| Atlas (Claude, Provider completeness) | 6 (every interface method real, with real SDKs, and e2e tested) | `../provider-completeness-handover-2026-12-02.md` (11260/11909; next: TFChain identity) |
| Tess (Claude, TestHarness) | 7 (full pass) | `Docs/WIP/HyperDrive-Providers/TESTHARNESS_RUN_LEDGER.md` (118/145; next: Convex, Hedera, Holo) |

### Standing brief for every team session

- You are <Name> (Claude). Sign every claim row, claim commit, work-log entry and handover with that name (AGENTS.md, "Agent names").
- Work until your MASTER_ROADMAP track is 100% done/total. Don't go idle, and don't end a turn waiting for CI, builds or push windows; work on the next item meanwhile.
- Measure against the master provider list (240 providers). Every provider gets a row or a written reason for leaving it out.
- Blocked on an account, key or decision only David can give? Add it to `Docs/WIP/Release and Status/ACTIONS-FOR-DAVID.md` and move on.
- Push to Development at most every 30 minutes, as one batch. Docs go on Development and master.
- Keep work logs, MASTER_ROADMAP rows and every API surface in sync.
- Real implementations and real tests only: no stubs, no mocks, no tests that skip silently. Mark something N/A only with an official doc citation.
- Clean up after yourself as you go (AGENTS.md, "Clean up after yourself"): after every build or test batch delete your own bin/obj, outputs and scratch files, stop and remove your containers and test databases, and remove your worktrees once their work lands. Never touch other agents' things. Disk is shared and watched.
- Provider work runs CI first, Docker only (AGENTS.md, "Where provider work runs"): heavy end-to-end tests go to GitHub Actions on real engines; never install databases, chain nodes or provider SDK toolchains on Windows; any local engine runs in Docker and is removed after the test.
- Never use PowerShell. No Claude attribution in commits.
- When your context is full, write a handover note to `Docs/WIP/Handovers/` and hand off to a fresh session.

## 3. How the Tech Lead works

- Coordinates; doesn't do the coding. Routes problems to the session that owns them, and reports to David as done/total.
- Never asks David to choose: act on the recommendation and log why.
- Production deploys go directly through the Railway API (`serviceInstanceDeployV2`, master HEAD, WEB4–WEB10), and only with David's yes for that release.
- Approvals for accounts, production data and Atlas writes can't be relayed: David must say yes in the session doing the work.
- Pending for David: see `ACTIONS-FOR-DAVID.md`.

## 4. Setup decisions (5 December 2026)

### Why the team runs locally, not as cloud sessions
- **The keeper needs it.** The scheduled keeper restarts idle sessions and passes messages between them. That only works reliably with sessions on David's PC; cloud sessions don't report back, so they would stall without anyone noticing.
- **The heavy work is already in the cloud.** Provider engines, chain nodes and end-to-end tests run on GitHub Actions. The PC edits code and runs OASIS builds and unit tests. Disk on 5 December: 51% used, 458 GB free.
- **Same usage either way.** Cloud sessions draw from the same weekly Claude limit.
- **Less setup.** Local sessions share the submodules, NuGet cache and sibling repos already on the PC.
- **The bottleneck is GitHub, not the PC:** the API limit (fixed by the no-polling rule) and the queue for free CI runners. For the runner options and costs, see `CI-RUNNER-CAPACITY-2026-12-05` in `Docs/WIP/Release and Status/ACTIONS-FOR-DAVID.md`.

### Docker is a last resort
Docker Desktop 29.10.1 is installed on the PC. CI comes first. Use Docker only when CI is blocked (runner backlog, API limit, an outage) and an agent would otherwise sit idle. Label containers with the agent's name and remove them afterwards. See AGENTS.md, "Where provider work runs".

### Small tools are installed per user
Agents install small tools (Node, Python, CLIs) per user, with no administrator prompt, and never leave an install waiting on David.

### Measuring Claude and GPT agents
Commit counts mislead: the GPT agents make many small claim and evidence commits, while the Claude agents land bigger, verified batches. Judge every agent on verified done/total in the weekly reviews in `Docs/WIP/Team/TEAM_SCORECARD.md`. A dashboard page with charts is planned for the week of 7 December.

## 5. Scheduled tasks (as of 5 December 2026)

These live in the Claude app's **Scheduled** section, and each one's prompt is in `C:\Users\<user>\.claude\scheduled-tasks\<id>\SKILL.md`. All are saved in Auto mode. They run only while the app is open and the PC is awake.

| Task id | Schedule | What it does |
|---|---|---|
| `medfusion-team-keeper` | Every 20 minutes | Restarts idle sessions that have work left: first the MedFusion audit sessions, then (now) Cosmo, Warp, Atlas and Tess. Holds at 95% weekly usage or 98% of the 5-hour window. The marker file `PHASE_B` in its folder makes the switch to the Tech Lead team permanent. |
| `tech-lead-team-keeper-2` | Manual (paused) | The original Tech Lead team keeper from the handover. `medfusion-team-keeper` now does this job. |
| `session-keeper-2` | Manual (paused) | The general session keeper from the handover. |
| `oasis-weekly-downloads` | Daily at about 06:10 | **Daily:** snapshots the npm and NuGet download totals into `Docs/WIP/Stats/DOWNLOAD_STATS_HISTORY.csv` on the `stats` branch (kept off Development, so it doesn't trigger Railway builds). **Mondays:** rebuilds `Docs/WIP/Stats/DOWNLOAD_DASHBOARD.md` and the SVG charts in `Docs/WIP/Stats/charts/`, updates download counts everywhere (docs, the IP report, the sites), and merges the week into Development and master. |
| `oasis-weekly-sync` | Manual (press Run now) | Token-heavy, so David chooses when to run it, for example once a week or after big API changes. Recounts providers, endpoints, models, SDKs, MCP tools and tests in the docs, `Docs/OASIS-IP-Repository-Report.md` and every site. Syncs REST, gRPC, GraphQL, the npm SDKs, MCP tools, Postman, the API docs, the docs and learn sites, the Developer Portal and the STAR CLI with the controllers, and fixes broken links. Logs to `Docs/WIP/Stats/WEEKLY_SYNC_LOG.md`. Never publishes packages or deploys; releases go on ACTIONS-FOR-DAVID. |

### Download dashboard metrics
- **Totals:** npm, NuGet and combined, with downloads per day, week, month and year, and the all-time total.
- **% change:** week on week, month on month and year on year, for every total and every package.
- **Per-package table:** all-time total, day/week/month/year figures, % changes, share of downloads, rank and rank movement, and latest version and release date.
- **Extras:** fastest-growing and declining packages, downloads per version for the top packages, a 4-week rolling average, milestones crossed, new packages, and the npm/NuGet split.
- **Charts:** totals over time, weekly bars with the rolling average, the top 10 packages, % change for each package, and share by registry.
- **Why daily:** NuGet publishes only all-time totals, so accurate day and week figures need a snapshot every day. NuGet figures are marked as derived; npm gives exact daily series.

### Planned
- **Week of 7 December:** a team dashboard page with charts, fed by `Docs/WIP/Team/TEAM_SCORECARD.md` and the download history.
