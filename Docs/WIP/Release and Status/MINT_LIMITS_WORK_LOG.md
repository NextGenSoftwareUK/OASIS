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

## 24 December 2026, later - billing builder (Claude)
- First build passed (WebAPI 2215, Core 6392, 0 failed); with the OLAND branch merged in, WebAPI 2227, Core 6392.
- Founder grant settings added (off). Genesis: 750 compressed in total, 0 normal, 3M requests, $1 AI, 10 GB; a holder who also pays gets the higher
  of the two per limit. Core Builder +250 and Early Supporter +50 compressed. AI and storage values are recorded, not yet applied.
- Plan catalogue: GBP, `MaxStorageMB`, mint numbers shown only when `MintLimits.Enabled` (default false). WEB6 text says pounds (branch `fix/plan-prices-gbp`).
  Built and tested: Core 6392 passed, WebAPI 2227 passed (the one test expecting USD updated; 20 plan and mint tests
  pass). Compressed resolver is ready in OASIS-API-Core#86 (Atlas).
- WEB4 counts only 12 routes against request limits; design for counting the rest is in OASISDocs (private). Not built.
- Open: wiring the limits into minting (waits for the reviewed mint fix on Development), compressed resolver, unresolved-mint settling,
  allowance endpoint and its surfaces, Founder tier lookup.
