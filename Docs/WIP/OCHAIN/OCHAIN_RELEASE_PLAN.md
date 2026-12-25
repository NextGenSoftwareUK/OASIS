# OCHAIN release plan

Olly (Claude), 24 December 2026. Design: [OCHAIN_DESIGN.md](../../Devs/OCHAIN_DESIGN.md). Work log: [OCHAIN_WORK_LOG.md](OCHAIN_WORK_LOG.md).

## Where it stands

- Stages 1 and 2 are both built and are in the same pull requests. Stage 1 cannot be released without the stage 2 code. That is safe, because everything is off by default, and anchoring has its own switch.
- The OCHAIN workflow passed on `2f49064fba` (run `51710382153`), with the review fixes: SQLite, MongoDB, a local EVM chain and a local Solana validator.
- HyperDrive contract validation passed on the same commit. Code coverage, Edge Runtime and the main CI/CD pipeline had not finished there at 23:05 on 24 December.
- The independent review found 4 blockers and 6 should-fix items, in both stages. All ten are fixed and tested, and the reviewer confirmed them on `2f49064fba`. The code may merge switched off once it is merged with Development and green.
- `Verified` is now only answered when the caller kept an earlier root or commitment and it is still the current one. Other matching data is `Consistent`, with a list of what is not proven.
- Stages 3 (validators) and 4 (token) are not started. Both need David's decision.

## What goes out, in order

Code first, then the pages that describe it. A document or SDK that arrives before the server would describe calls that answer 404.

| Step | Goes out | Where | Needs |
|---|---|---|---|
| 1 | Core code | [OASIS-API-Core 61](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/61) | Review of stages 1 and 2 |
| 1 | STAR CLI `ochain` commands and the two STAR DNA templates | [STAR-ODK 49](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/49) | Step 1 review |
| 1 | WEB6 MCP tools and catalogue | [OASIS-WEB6 73](https://github.com/NextGenSoftwareUK/OASIS-WEB6/pull/73) | Step 1 review |
| 2 | WEB4 API, providers, DNA class and copies, Postman and the docs in the OASIS repo | [OASIS 739](https://github.com/NextGenSoftwareUK/OASIS/pull/739) | Step 1 merged, then the gitlinks and Railway pins moved to the merged commits |
| 3 | WEB4 and WEB6 deployed to dev, OCHAIN still off | Railway | Step 2 |
| 4 | OCHAIN switched on in dev, then the two screens tested on it | Dev DNA | David's yes, see "Switching on" |
| 5 | npm `@oasisomniverse/web4-api` | [SDK 19](https://github.com/NextGenSoftwareUK/OASIS-API-Javascipt-Package-WEB4/pull/19) | Live routes, and `NPM-SDK-PUBLISH-2026-12-24` in ACTIONS-FOR-DAVID |
| 5 | npm `@oasisomniverse/mcp-server` | `publish-mcp.yml` | Step 3. The version is an input to the workflow; npm already has 3.1.0 |
| 5 | Docs site and Learn site | [Docs 5](https://github.com/NextGenSoftwareUK/OASISDocsWebsite/pull/5), [Learn 4](https://github.com/NextGenSoftwareUK/OASISLearnWebsite/pull/4) | Live routes |
| 6 | "Verify a Holon" screens | [OPORTAL-JS 14](https://github.com/NextGenSoftwareUK/OPORTAL-JS/pull/14), [Web4Site 2](https://github.com/NextGenSoftwareUK/Web4Site/pull/2) | Step 4 passed. The sandbox one also needs `work/sandy-sandbox-visual-gates` merged |

OASIS pull requests 727 and 730 change `MongoDBOASIS.Activation.cs`, and 727 also changes three more files that 739 changes. Whichever lands second has to merge a few lines.

## Surfaces that go out with stage 1

The stage 2 routes are in the same files, so they go out together.

| Surface | What changes | Pull request |
|---|---|---|
| REST | `GET /api/ochain/verify/{holonId}`, `GET /api/ochain/proof/{holonId}/{version}`; `includeProofs` in CQL requests. Stage 2: `anchors/{window}`, `anchor/{anchorId}`, `anchor-proof/{holonId}/{version}`, `POST anchor/{holonId}` and `POST anchor/{anchorId}/retry` (both Wizard only) | OASIS 739 |
| gRPC and GraphQL | The same operations, generated from the controllers | OASIS 739 |
| Postman | `WEB4-Full-API.postman_collection.json` | OASIS 739 |
| Docs in the OASIS repo | `OChain-API.md` (new), `CQL-API.md`, `Data-API.md`, WEB4 `README.md`, `OCHAIN_DESIGN.md`, `OASIS_DNA_Reference.md`, `RAILWAY_AND_DNA_VARIABLES.md`, `CQL_WEB4_AND_STAR_CLI.md`, `STAR_CLI_Comprehensive_Guide.md` | OASIS 739 |
| DNA | `OASIS.OChain` in the C# class and the JSON copies | OASIS 739, STAR-ODK 49 |
| STAR CLI | `ochain` commands | STAR-ODK 49 |
| MCP | 7 tools: `web4_ochain_verify`, `web4_ochain_proof`, `web4_ochain_anchors`, `web4_ochain_anchor`, `web4_ochain_anchor_proof`, `web4_ochain_anchor_now`, `web4_ochain_anchor_retry` | OASIS-WEB6 73 |
| npm SDK | New `oChain` module and `includeProofs` in CQL | SDK 19 |
| Docs site | `reference/data.html`, `reference/cql.html`, `sdks/web4-api.html` | OASISDocsWebsite 5 |
| Learn site | Tutorial 18, COSMIC ORM and CQL | OASISLearnWebsite 4 |

SDK 19 also catches up with routes that other work changed on Development: the three private-key calls that moved the key into the request body, email and password changes, group invitations, the OIDC client route, the HoloNET sandbox module, and two removed NFT file calls. The key and NFT changes break older callers, so the release notes must say so.

## Switching on

Nothing here is done by merging or deploying.

1. **Dev, stage 1.** Set `OASIS.OChain.Enabled` and `CoveredHolonTypes` for one or two types. Do it on every node that writes to the same database at the same time: a node with OCHAIN off removes the stamp when it saves, and later checks then report `Suspect`.
2. **Check on dev.** Save, verify and prove a holon; compare save times with OCHAIN off; run the two screens. Earlier versions can only be proved where the provider keeps them: MongoDB always, SQLite only with `IsVersionControlEnabled`.
3. **Dev, stage 2.** Only after `work/ochain-anchoring` is green, reviewed and merged. Set `Anchoring.Enabled` with one provider on its devnet or testnet and a separate wallet that holds only test funds. The provider must not be on a replication or failover list. The primary store must be MongoDB or SQLite.
4. **Watch it for a day:** each finished hour that has changes gets one anchor, a proof reaches the chain, and a failed send is retried without a second record.
5. **Staging and production** follow the weekly release, with OCHAIN off until David picks what to cover.

**Turning it off:** set `Enabled` to false. The next save of each holon removes its stamp, so its chain ends there and starts again if OCHAIN is switched back on. Keyed seals are not affected.

## Stage 2: what is left

| Item | State |
|---|---|
| Batches, chain writers, schedule, on-demand anchoring, proofs, all API surfaces | Built, green in the OCHAIN workflow on `2f49064fba`, with the review fixes |
| Independent review | The ten findings are confirmed fixed. The follow-up work on anchoring (A1 to A5) is green in the OCHAIN workflow on `0ca84c1c39`; anchoring stays off until the reviewer has confirmed it |
| Anchoring on a public devnet | Not run; only local chains have been used |
| Anchoring from primaries other than MongoDB and SQLite | Not built; the job stops and says so |
| Mainnet | Refused unless `AllowMainnet` is on and both `MainnetMaxFeePerTransaction` and `MainnetMaxFeePerDay` are raised from 0. Needs David's approval |

The review should look hardest at the lease between nodes, a send that cannot be confirmed, the mainnet guard and the Wizard-only route, because those are where money or a double send is at risk.
