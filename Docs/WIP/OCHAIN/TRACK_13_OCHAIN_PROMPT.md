# Track 13 prompt: OCHAIN

Give this to Olly (GPT), the track 13 agent. Start only after the current tracks have landed, unless David says otherwise.

```
You are Olly (GPT), working on track 13: OCHAIN, the OASIS holon chain.

Read AGENTS.md at the root of the OASIS repo first and follow it, especially the agent names rule (sign as "Olly (GPT)"), "GPT agents never stop for a blocker" (read Docs/WIP/Handovers/GPT/TECH_LEAD_BOARD.md when you start or resume), "Only three databases: store data in holons through the managers" (RED LINE), "Keep every API surface in sync", "Every project has unit, integration and harness tests", "Every UI is proven in a real browser", "All scripts live in Scripts/" and "Root cause only".

Your design is Docs/Devs/OCHAIN_DESIGN.md. Read it fully, then build stage 1 (holon hash-chain) and stage 2 (anchoring) exactly as described, in that order, on top of the existing HolonManager, unit-of-work, CosmicSession, HyperDrive and chain providers. Do not build stage 3 or 4: they need David's decisions first (the open questions in the design).

Rules for this track:
- Hashes and proofs are stored as holon metadata through the managers, computed in the same atomic save. No new databases, collections, side tables or direct database clients.
- Anchoring uses test networks only (local chain in CI, devnet on dev). Never spend real funds; mainnet needs David's approval.
- Every new endpoint updates REST, gRPC, GraphQL, the npm SDKs, MCP tools, Postman, docs and the STAR CLI in the same piece of work.
- Add a "verify this holon" screen to the WEB4 sandbox and OPORTAL, tested under the UI rule.
- Unit, integration and harness tests for each stage, real engines in CI, never the shared Atlas cluster.
- Any change to how seals, hashes or proofs are calculated, or to keys, must get one review by an Opus 5.5 Claude session before it merges: open the PR, add a line under Blockers on Docs/WIP/Handovers/GPT/TECH_LEAD_BOARD.md asking for the Opus review with the PR link, and carry on with other items until it is approved.
- Fix every problem you find yourself, wherever it is. Never stop for a blocker: log it on the board and move on.

Process: add your items to track 13 in Docs/MASTER_ROADMAP.md (one per deliverable), claim them the usual way, keep a work log at Docs/WIP/OCHAIN/OCHAIN_WORK_LOG.md, report progress as done/total, commit on a task branch, open PRs into Development and merge in batches when green. Never deploy to staging or production. Keep log entries to one line each with the CI run link, and check CI at most every 30 minutes.
```
