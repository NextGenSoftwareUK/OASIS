# Gardens, places and OLAND on holons: work log

Split out of PR 651 on the Tech Lead's instruction. Billing, usage outboxes and MFA are not in this change.

## 2026-12-23 - Split branch `claude/our-world-holons` (Claude)

- Gardens, the places credit budget and OLAND orders, claims and receipts are holons in the environment's one database (`OurWorldHolonStore`). The `OLand.MongoDatabase` DNA key is removed from every copy.
- `HolonOLandOrderStore` carries the PR 713 rules: `Reverse` keeps the parcels once a token exists (`OLandOrder.HoldsMintedToken`), `ExpireUnstarted`, attaching a checkout session only while the order is starting, and recording a mint result after a refund.
- No old data is moved (David): the new code starts with empty holon stores and the old collections and databases are left exactly as they are.
- Core: `NextGenSoftwareUK/OASIS-API-Core` branch `feat/our-world-bounded-counter` (bounded counter and distance ordering). It merges first. STAR ODK: branch `chore/our-world-oland-dna-key`.
- Mongo provider: a point lookup by identity uses the `HolonId` index.
- Railway: nothing to change; the removed DNA key is ignored if still present.
- Open: test results, native replica-set results from CI.

## 2026-12-23 - Review fixes (Claude)

- All four findings of the private review are addressed (details in OASISDocs, Security).
- The feature now needs `OASIS.Security.RecordIdKey` (already set for WEB4 in every environment; never rotate it) and refuses to start without it.
- Core: branch `feat/our-world-system-records`, on top of OASIS-API-Core#73; it replaces the pin of OASIS-API-Core#74's branch.
- The smaller read-limit and retry-paging notes are left as they are.
- Before any deploy: the Atlas smoke test must pass (the Tech Lead dispatches it).
- Unit tests: Core 6384 and WebAPI 2215 passed, 0 failed. Open: the native replica-set tests in CI.

## 24 December 2026 - follow-up branch claude/oland-mint-results (billing builder (Claude))
OLAND delivery mints and saves one parcel at a time; Wizard-only `mint-retry` and `parcels/{parcelId}/mint-check`; nearby gardens paged
(`offset`, `limit`); reward retry reads one page. Compiled and unit tests run together with claude/mint-limits: WebAPI 2227 and Core 6392 passed, 0 failed
(real-Mongo tests run only in CI). Open: SDK, MCP, Postman and docs for the two new
endpoints and the paging parameters.
