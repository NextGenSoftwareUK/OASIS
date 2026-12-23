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
