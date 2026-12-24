# Monthly mint limits: work log

Branch `claude/mint-limits` (parent), `feat/mint-allowance` (Core), `feat/mint-limits-dna` (STAR ODK). Development only.

| Part | State |
|---|---|
| Allowance rules and stored counter (Core) | Done; 6390 Core tests passed with the rules |
| Counter store tests, idle-test fix | Written, not yet run |
| Plan limits in DNA and every copy, WEB4 allowance by plan | Written, not yet compiled |
| Wiring into minting and remints (needs the mint security fix branch and the compressed resolver) | Open |
| Unknown-mint resolution, Wizard settle, "my allowance" endpoint | Open |
| Mongo provider keeps only the current version of the counter | Open |
| APIs, SDKs, MCP, Postman, docs, sites | Open |
| Real-database integration tests and harness (CI) | Open |

## 24 December 2026 - Billing builder (Claude)
Built the counter and its rules, then the plan settings and WEB4 allowance. A local build pause is on, so the newest code is uncompiled.
The two DNA files with no SubscriptionConfig section (Core test override, OASIS_DNA_SYSTEM.json) were left unchanged. No live setting
needs adding: the defaults are in code.
