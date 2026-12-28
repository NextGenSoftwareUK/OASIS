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

## 25 December 2026 - billing builder (Claude)
- Moved onto current Development as `claude/mint-limits-v2` (parent), `feat/mint-allowance-v2` (Core) and `feat/mint-limits-dna-v2`
  (STAR ODK). The older branches stood on OASIS#774, which conflicts with Development, so no CI could run on them. The new branches
  do not need #774. These supersede the branches named at the top of this log.
- Uncompiled locally (no builds on this PC): CI on the draft PR is the first compile of the port.
- Found: every mint path is already admitted in one place, `NFTManager.AdmitMintAsync` (ONODE Core), which today allows Wizards only.
  The plan limits go there: Wizards stay unlimited; with `MintLimits.Enabled` off (default) nothing changes; with it on, a caller with
  no allowance gets "NFT minting requires an active subscription. Please upgrade to a paid plan to use this feature."
- Open: that wiring (agreeing the ONODE Core files with the compressed-mint work, OASIS#814/#835), then the rows marked Open above.
- Retries: a journaled mint (Solana with an IdempotencyKey) that is retried now resumes its reservation, so it is counted once.
- Found: OASIS#769 (open, conflicted) already has the single permission check, with the agreed refusal message, on every mint path.
  The quotas go on top of it, so wiring waits for a merge order (#769, then the compressed-mint work). Founders with no paid plan
  will need that check to admit them.

## 25 December 2026, later - billing builder (Claude)
- Merge order (Tech Lead): #831, #769, #835 and #814, then these quotas. The branch now stands on #769 and on
  `work/atlas-solana-mint-journal`; rebase as each lands.
- The quotas are wired into the one mint check: held before minting; minted ones count; what was certainly not sent is given back
  once; an outcome that is unknown keeps its slot until the month ends. Wizards and paid orders are not counted. A provider with
  no mint journal cannot prove a failed call sent nothing, so its failed calls keep their slot.
- Going over the limit has its own message and HTTP 403; the agreed no-subscription message stays with #769's check.
- The direct Solana mint routes (#769) do not go through the NFT manager and are not counted yet.
- Founders: off. There is no server-side record of a verified Founders holding to read; asked the Tech Lead.
- Uncompiled until CI. Integration test against a real engine and the harness are still to do.

## 25 December 2026, Founders holdings - billing builder (Claude)
- Built to the Tech Lead's definition, off unless `MintLimits.Founders.Enabled`: an avatar proves a wallet by signing a
  one-time challenge; a Founder NFT counts only if its mint address is on the sold list (holons, written only by the shop's
  server-to-server call with `MintLimits.Founders.ShopKey`) and a proven wallet owns it on chain now (DAS `getAsset`).
- Ownership is asked at every Founder-counted mint. One NFT gives one avatar its allowance per month. When the chain cannot
  be asked, the Founder part is refused with a message and a paid plan still works.
- Endpoints: `POST /api/founders/sales`, `/wallet-challenge`, `/wallet-proof`, `/claim`.
- Order data for the shop: asked Atlas. SDKs, MCP, Postman and docs for these endpoints are still to do, before switching on.
- Railway, before switching on: `ShopKey` (a new random secret), `SolanaOASIS.DasRpcUrl`, `OASISSystemAccountId`.
- Uncompiled until CI.
- The three direct Solana mint routes (REST, GraphQL, gRPC) are now counted, one normal NFT each.
- Core now refuses an ordinary save of a Founders record. Added `WebAPI.Mint.IntegrationTests` and `WebAPI.Mint.TestHarness` (real MongoDB replica set in CI; the chain is a loopback DAS endpoint, so ownership on a real chain is not proven yet).
- Shop order data (from Atlas): tiers are `genesis`, `core`, `supporter`; one NFT per order; the shop must send the mint address from the mint reply (`mintAccount`), which it does not store yet. Still to do in the shop (Atlas): call `/api/founders/sales` on order `minted`, stacked on its PRs 20-23.

## 25 December 2026, #769 merged in - billing builder (Claude)
- Tech Lead: paid plans and Wizards can mint. Removed `OASIS.NFT.PaidPlanMintingEnabled` and its "not available yet" refusal, and
  `MintLimits.Enabled`: the limits now always apply, so releasing this PR is what switches them on. Founders stays off.
- Without `OASIS.OASISSystemAccountId` there is nowhere to count, so paid plans are refused (503); Wizards and paid orders still mint.
- Added a test per plan and meter (Free, Bronze, Silver, Gold, Enterprise): mints up to the limit, then `MINT_LIMIT_REACHED`.
- Uncompiled until CI.

## 25 December 2026, API surfaces - billing builder (Claude)
- Added `GET /api/subscription/mint-allowance` (REST, GraphQL `myMintAllowance`, gRPC `GetMyMintAllowance`), NFT-API docs, the
  Postman collection, and the JavaScript SDK (draft OASIS-API-Javascipt-Package-WEB4#31, tests not run).
- MCP: no typed tool; the MCP server reaches REST routes through its generic `web4_request`.
- Still to do: the public docs and learn websites, and the OPORTAL allowance line.

- Storage: allowance holons ask for current-version-only history. The MongoDB provider support for that is on the holon billing
  branches (`holon-billing/mongo-foundation`), not on Development, so until those land every counter version is kept (correct,
  only more storage). Not copied here, to avoid two versions of it.

## 25 December 2026, launch surfaces (all drafts, none merged or published; release together with OASIS#842)
| Surface | Where | State |
|---|---|---|
| Plan data (feature lines and mint numbers) | OASIS#842 | written, not run |
| REST, gRPC, GraphQL allowance | OASIS#842 | written, not run |
| NFT-API docs, Postman | OASIS#842 | written |
| MCP | none needed | reached through `web4_request` |
| JavaScript SDK | OASIS-API-Javascipt-Package-WEB4#31 | draft, tests not run |
| OPORTAL plan table (from plan data) and remaining mints (Usage tab) | OPORTAL-JS#23 | draft, not tested |
| STARNET plan cards (from plan data) and remaining mints (Usage page, which showed sample figures) | STARNET#10 | draft, not built |
| Pricing comparison table | oasisweb4.com#11 | draft |
| Docs website | OASISDocsWebsite#8 | draft |
| Tutorial | OASISLearnWebsite#8 | draft |

Still open: no browser tests for the two new screens; the STARNET page has not been built.

## 25 December 2026, tier supply - billing builder (Claude)
- Recorded Founders sales now stop at the published supply (Genesis 20, Core Builder 50, Early Supporter 100, per network), counted
  in one holon per tier. This closes the gap noted earlier. Written with a test, not yet run.
- OLAND update fix (separate): draft OASIS#849, not yet run.

## 25 December 2026, first CI results - billing builder (Claude)
- Run 51792366959: the WebAPI builds; 174 ledger protocol tests and 12 mint store tests on a real MongoDB replica set passed.
- Fixed before that: braces broken in the remint method by an earlier merge (ONODE Core feat/mint-quotas 83de04aa).
- WebAPI unit tests not yet run (a new test did not compile; fixed, run 51803411151 queued). Other #842 workflows not yet run.

## 2026-12-25: OASIS#769 taken over and merged into this branch

- The Tech Lead moved the shared mint check (#769) to the billing builder. Development merged in; fixed the two failing WebAPI tests (four caller-signed routes listed with reasons; the test server now sets the caller context as the sign-in middleware does), regenerated the MCP tool catalogue and synced the STAR Railway pin. Head `219594252d`.
- That head is merged into this branch (`a5ee50a244`). Protected record types now use `OwnedRecordTypes` constants, with the mint allowance, mint attempt and Founders types (including `founderSold`, which was not listed before).
- Open: CI for both is queued behind a GitHub runner backlog, so neither is proven. Solution Integrity stays red until the Core, ONODE Core, STAR and WEB6 branches merge. Core Development `580dfed493` (sign-in fix) must go into #769's Core branch with the next push.

## 2026-12-25: fixes from the private review (billing builder, Claude)

- The three faults the review held the change on are fixed, with tests; details are in the private report in OASISDocs. Also reworded three refusals that said "available yet".
- Not done: a failed mint without proof that nothing was sent still keeps its slot until the month ends.
- Not proven: no CI run has finished on these commits.

## 2026-12-25: review fixes and system account lookup (Claude)

- A failed mint that certainly sent no transaction gives its slot back; an unknown outcome stays counted and the answer says so.
- The limits now read the OASIS system account id at each mint. Start-up looks that account up by its fixed email and fills the id in, so nothing has to be set by hand.
- Pushed; CI result not yet seen. Still open: port onto the live line.

## 2026-12-25: preflight refusals, failed-mint wording, live port started (Claude)

- A transaction the node refuses in preflight gives its slot back and raises a low-wallet alert; no answer keeps the slot.
- NFT-API and the plan features say what happens to a slot when a mint fails. Later chain check designed in Docs/WIP/Subscriptions/MINT_SLOT_RECHECK_DESIGN.md.
- Reviewer tests and WEB6 tool corrections pushed. Nothing since the 12/12 integration run has been built.
- Live port: kept in OASISDocs until its base is released. Open: hand-merge the quota code into live ONODE Core, then WEB6 and the parent.

- WEB6 mint tools have their own client with a timeout per NFT and send an IdempotencyKey; mint-and-place now passes IdempotencyKey and Compressed to the manager (no controller test yet). Not built.

## 2026-12-25: system account on admitted-storage hosts (billing builder, Claude)

- Found while porting step 1: a host booted for prepared storage admission has no OASISSystemAccountId, so every counted mint and every Founder record write would be refused. Both now look the account up on first need (SystemAccountId), without writing the shared settings. Not compiled or tested.
