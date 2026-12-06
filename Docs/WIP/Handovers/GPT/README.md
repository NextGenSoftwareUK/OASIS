# GPT (Codex) agents handover: move to a new PC

The GPT agents paused when their tokens ran out (they reset on Friday). Their work state is already in the repo:

- Repo rules for every agent: `AGENTS.md` (repo root)
- Work claims: the `claims` branch, `WORK-CLAIMS.md`
- GPT ledgers and status: `Docs/WIP/COSMIC ORM/GPT_*` (for example `GPT_COSMIC_CURRENT_STATUS.md`). Their COSMIC parity rows were taken over by Claude and are done (168/168).

## On the new PC

1. Install the Codex app and sign in again. Never copy `auth.json`.
2. Global Codex rules: copy `codex-config/AGENTS.md` to `C:\Users\David\.codex\AGENTS.md`.
3. Automation: recreate `standup-summary` from `codex-config/standup-summary.automation.toml`.
4. Optional, for full GPT chat history and goals: copy `C:\Users\David\.codex\` from the laptop (about 3 GB, mostly `sessions`), leaving out `auth.json`, the `*.lock` files and `cache`.
5. When tokens reset, give each GPT agent its prompt from `GPT_AGENT_PROMPTS.md`, which points it at `AGENTS.md`, the `claims` branch and `Docs/MASTER_ROADMAP.md`. They take unclaimed items, and the Tech Lead coordinates so they don't overlap the Claude sessions.
