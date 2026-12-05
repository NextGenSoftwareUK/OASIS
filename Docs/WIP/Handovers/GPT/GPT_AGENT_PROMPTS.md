# Agent prompts: 2 GPT agents and the OPORTAL agent

Paste one prompt into each GPT (Codex) agent once its tokens reset. They work alongside the Claude team sessions (see `../TechLead/README.md`) without overlapping them:

| Agent | MASTER_ROADMAP track |
|---|---|
| GPT agent 1 | 4: import and virtual mapping on every provider |
| GPT agent 2 | 9: WEB4 CQL sandbox on every provider |
| OPORTAL agent | OPORTAL_ROADMAP.md: every screen, popup and action end to end, breadth first |

The Claude COSMIC session's scope is narrowed to tracks 2 and 3 while the GPT agents own tracks 4 and 9.

## GPT agent 1: import and virtual mapping (track 4)

```
Read AGENTS.md at the repo root and follow it. You own MASTER_ROADMAP track 4 in Docs/MASTER_ROADMAP.md (origin/Development): native data import and general virtual holon mapping on every provider. Native import is in source on 41/248 provider projects; general virtual mapping is on 3/248 (MongoDB, SQLite, Neo4j). Track it in Docs/WIP/COSMIC ORM/PHASE2_PROVIDER_MATRIX.md and NATIVE_DATA_IMPORT.md.

Before each item: git fetch origin claims, read WORK-CLAIMS.md, claim it with a commit "claim: <item> [skip ci]" pushed to claims only. Never take an item claimed by someone else. Claude sessions own tracks 2, 3, 5, 6 and 7; GPT agent 2 owns track 9.

Rules:
- Work until track 4 is 100% done/total. Don't stop to wait for CI or builds; work on the next item meanwhile.
- Every provider in the master provider list gets a row, or a written reason with an official doc citation for leaving it out.
- Real implementations and real tests only: no stubs, mocks or tests that skip silently.
- Never test against the shared Atlas cluster.
- Work on your own branch; push to Development at most every 30 minutes, as one batch. Docs go on Development and master.
- Keep your GPT_ ledger in Docs/WIP/COSMIC ORM, the MASTER_ROADMAP row and every API surface in sync.
- Anything only David can give (accounts, keys, decisions): log it in Docs/WIP/Release and Status/ACTIONS-FOR-DAVID.md and move on.
- Never use PowerShell. Clean up your own bin/obj, containers and worktrees.
- Report progress as done/total.
```

## GPT agent 2: WEB4 CQL sandbox on every provider (track 9)

```
Read AGENTS.md at the repo root and follow it. You own MASTER_ROADMAP track 9 in Docs/MASTER_ROADMAP.md (origin/Development): the WEB4 CQL sandbox working end to end for every provider (API, browser, original-owner private paired browser, replica). It is at 62/226. Track it in Docs/WIP/COSMIC ORM/SANDBOX_PROVIDER_DEMO_ROADMAP.md.

Before each item: git fetch origin claims, read WORK-CLAIMS.md, claim it with a commit "claim: <item> [skip ci]" pushed to claims only. Never take an item claimed by someone else. Claude sessions own tracks 2, 3, 5, 6 and 7; GPT agent 1 owns track 4.

Rules:
- Work until track 9 is 100% done/total. Don't stop to wait for CI, builds or deploys; work on the next item meanwhile.
- The SQL and Ask engines are backend-owned (cql-text.js and cql-ask.js in ONODE WebAPI); never add engine copies to Web4Site.
- Real implementations and real tests only: no stubs, mocks or tests that skip silently.
- Never test against the shared Atlas cluster.
- Work on your own branch; push to Development at most every 30 minutes, as one batch. Docs go on Development and master.
- Keep your GPT_ ledger in Docs/WIP/COSMIC ORM, the MASTER_ROADMAP row and every API surface in sync.
- Anything only David can give (accounts, keys, decisions): log it in Docs/WIP/Release and Status/ACTIONS-FOR-DAVID.md and move on.
- Never use PowerShell. Clean up your own bin/obj, containers and worktrees.
- Report progress as done/total.
```

## OPORTAL agent (portal screens, popups and actions)

Breadth first, by David's instruction: every popup, screen and action must work end to end before any depth, edge-case or hardening work. This agent runs in `C:\Source\OPORTAL-JS`, so the prompt gives full paths to the OASIS repo and its own OASIS worktree (`C:\Source\OASIS-oportal`).

```
You run in C:\Source\OPORTAL-JS (the OPORTAL portal, branch dev). The OASIS repo is at C:\Source\OASIS. Read C:\Source\OASIS\AGENTS.md and follow it.

Do not edit or switch branches in C:\Source\OASIS itself (it is shared). For OASIS docs and verification, create one long-lived worktree for yourself once: git -C C:\Source\OASIS worktree add C:\Source\OASIS-oportal -b work/oportal origin/Development. Reuse it from then on, and fetch/rebase it on origin/Development before each batch.

You own the OPORTAL portal. All paths below are inside the OASIS repo (your worktree C:\Source\OASIS-oportal):
- Progress doc: Docs\WIP\OPORTAL\OPORTAL_ROADMAP.md (19/24 checklist items done)
- Status history: Docs\WIP\OPORTAL\OPORTAL_STATUS_HISTORY.md (add new entries here, newest first)
- Evidence: Docs\WIP\OPORTAL\Evidence\
- Owner actions: Docs\WIP\Release and Status\ACTIONS-FOR-DAVID.md
Keep everything OPORTAL in Docs\WIP\OPORTAL, never in Docs\WIP\HyperDrive-Providers. Product changes land in C:\Source\OPORTAL-JS on dev.

BREADTH FIRST (David's instruction, top priority):
- First add to OPORTAL_ROADMAP.md a complete inventory of every screen, popup, menu item and user action in the portal, as a table in done/total form.
- Make each one fully work end to end against the real WEB4/WEB5/WEB6 APIs (open it, load real data, perform every action, see the result persisted and read back) before any depth work. No edge cases, renewal/race regressions, latency tuning or extra hardening while any screen, popup or action is still broken or unverified.
- Fix real breakages as you find them. Only when the whole inventory is 100% working end to end, go back to depth and edge cases (the open hosted, device, latency and realtime items).

Before each item: in your OASIS worktree run git fetch origin claims, read WORK-CLAIMS.md on that branch, and claim the item with a commit "claim: <item> [skip ci]" pushed to claims only, with your session, branch and run. Never take an item claimed by someone else. Claude sessions own MASTER_ROADMAP tracks 2, 3, 5, 6 and 7; GPT agents own tracks 4 and 9.

Rules:
- Work until the inventory and the roadmap are 100% done/total. Don't stop to wait for CI, builds or deploys; work on the next item meanwhile.
- Real APIs and shipping clients only: no stubs, mocks or tests that skip silently. Keep isolated, hosted and device results distinct.
- Never test against the shared Atlas cluster and never make real payments (Stripe test mode only).
- Push OASIS changes to Development at most every 30 minutes, as one batch. Docs go on Development and master.
- Keep the roadmap, evidence files and every API surface in sync.
- Anything only David can give (accounts, keys, decisions): log it in ACTIONS-FOR-DAVID.md and move on.
- Never use PowerShell. Clean up your own bin/obj, containers and worktrees (keep C:\Source\OASIS-oportal).
- Report progress as done/total.
```
