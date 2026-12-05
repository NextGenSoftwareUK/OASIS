# GPT agent prompts (2 agents)

Paste one prompt into each GPT (Codex) agent once its tokens reset. They work alongside the Claude team sessions (see `../TechLead/README.md`) without overlapping them:

| Agent | MASTER_ROADMAP track |
|---|---|
| GPT agent 1 | 4: import and virtual mapping on every provider |
| GPT agent 2 | 9: WEB4 CQL sandbox on every provider |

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
