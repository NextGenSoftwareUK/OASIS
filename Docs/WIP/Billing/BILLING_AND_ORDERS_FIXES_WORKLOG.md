# Billing, OLAND orders and settings fixes: work log

Branch `fix/billing-and-orders` (from integration/audit3-fixes). Local only; not pushed.

## Progress

| Item | State |
|---|---|
| Delegated grants count the per-call fee | done (1/1) |
| OLAND stale holds released (quote, checkout, native grace) | done (1/1) |
| OLAND mint result recorded after disconnect | done (1/1) |
| OLAND refund / dispute handling | done (1/1) |
| Stripe error text hidden; checkout reservation released on refusal; plans failure cached | done (1/1) |
| Return URL allow-list (new DNA key) | done (1/1) |
| Overage consent blocked while a failed payment stands | done (1/1) |
| Privacy flags enforced (showKarma, requireTwoFactor) | partial (2/9 flags; rest reported) |
| OLAND manager: checked price, bad holons skipped, type check, body-trusted purchase overload removed | done (1/1); 3 of 4 new tests red on old code |
| Karma text bounds and paged reads | partial (per-entry ledger needs Core) |
| Settings profile save touches only changed fields | partial (field-level Core update needed) |

## 2026-12-21

- Implemented all in-scope fixes with tests in `ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests`.
- New DNA key `SubscriptionConfig.AllowedReturnOrigins` added to all 24 copies and the DNA reference; `check_dna_key_sync.py --require-submodules` passes 24/24. Railway `OASIS_DNA_JSON` and the encrypted `OASIS_DNA_SYSTEM.json` are not updated.
- SDK, docs, OASISDocsWebsite updated; Postman and MCP route catalogue need no change (routes unchanged, query args only).

- OLAND manager (ONODE Core submodule, branch fix/billing-and-orders): price uses checked arithmetic with a cap of 1024; the list skips and reports malformed holons (warning); load checks the holon type; the `PurchaseOlandAsync(IOLandPurchase)` overload had no production caller and is gone.

## 2026-12-22 (round 2, Sonnet 5.5 session)

Done, each with tests in `ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests` (new `OLandReversalAndRaceTests`, `StripeReturnUrlTests`), the ONODE Core and API Core unit projects and the Mongo protocol tests (CI only; they need a disposable replica set):

- FB-BIL-1: releasing a checkout that has no Stripe session and attaching a session are exclusive on the order record (`ExpireUnstarted`, `AttachStripe` needs `checkout_starting`). `BeginCheckout` refuses an expired unstarted checkout and, if it loses the race, expires the Stripe session it just made. The test store now applies the same filters as Mongo.
- FB-BIL-2 and the parcels decision: `Reverse` moves an order between states in one transaction. A full refund or lost dispute releases the parcels, an open dispute holds them, a won dispute restores the order, a partial refund keeps it paid. Reversals that arrive before the grant are recorded, so a later paid read cannot grant the order. `VerifyStripe` also reads the payment's charge (refunded or disputed).
- FB-BIL-3: `CompleteMint` filters only on the mint state, so a refund during a mint keeps the transaction id; minted metadata is served after a refund.
- FB-BIL-4: Stripe, HTTP and timeout failures in the gateway become `OLAND_PAYMENT_UNAVAILABLE` (the hold is kept).
- FB-BIL-5: the checkout create and the recording of its session no longer use the caller's cancellation token; a reconcile that finds nothing after 25 hours releases the reservation.
- FB-BIL-6: `AllowedReturnOrigins` replaces the defaults when configured; the dev portal is in `OASIS_DNA.Development.json` (see ACTIONS-FOR-DAVID for the other copies and Railway).
- FB-BIL-7, 8: the grant is charged the actual cost plus the request fee (no cap at the reservation); the reserved grant charge is stored on the operation and release takes back exactly that. Operations reserved by an earlier build are stamped once at start-up with the figure they added.
- FB-BIL-9 (part): karma text bounds are now in Core `KarmaManager` for REST, GraphQL, gRPC and MCP.
- FB-BIL-12: one accepted-type set (OLand and Default) for load, update and delete; the price cap reads DNA `OLand.MaximumParcelsPerOrder`.
- FB-BIL-13: the duplicate overage-block paths are deleted; protocol tests cover the free-plan save, consent while blocked, `ReleaseCheckoutAsync` and the grant overrun and release.
- FB-BIL-14: URLs with control characters are refused.
- FB-BIL-11: closed by the stale-save work (`UpdateAvatarProfileFieldsAsync`, see `STALE_AVATAR_SAVES_WORK_LOG.md`).

Open (not done in this pass):

- FB-BIL-9: `showKarma` on gRPC, GraphQL, MCP and the leaderboard, and `requireTwoFactor` derived from MFA in Core `SettingsManager`.
- FB-BIL-10: the per-entry karma ledger (or revision-checked save for `AvatarDetail`) and read paging in the query.
- FB-9 (part): link `profileVisibility` to the per-avatar sharing system (Core has no sharing system to link to yet).

FB-9 done in this pass: the seven privacy settings and five system display settings that guard no served data are retired in Core `SettingsManager` (not returned, dropped on write; nothing in the code, docs or SDKs referenced them). The list for Mike is in ACTIONS-FOR-DAVID (`BILLING-RETURN-ORIGINS-2026-12-22`).

Known test failures on this branch that are not caused by it: `AccountSurfacePolicyTests.GrpcRegisterStoresOnlyATypeTheCallerMayChoose` (Wizard case) and `OidcSignInChecksTests.Exchanging_a_code_issues_a_new_hashed_refresh_token_and_never_the_stored_one`. Both come from merging this branch with the integration branch, where commit `60e201fd0a` ("Tests follow the combined rules of the merged branches") already updates them.

## Open items

- Refund policy for partial refunds (currently ignored).
- Remaining privacy flags have no serving place: remove from API/UI or enforce where served.
- Core: field-level avatar update method; per-entry karma ledger or revision-checked save.
- Periodic OLAND sweeper (needs a store method; conflicts with PR 651 holon store).
- Mint versus reversal race in `CompleteMint`.
- PR 651: `ReleaseCheckoutAsync` must also be implemented in its holon checkout journal.

### 2026-12-22 (round 3, Sonnet session): Opus review H1, OLand refund after mint

- Fixed: a refund of an order whose NFT was minted, is being minted or needs reconciliation no longer deletes its parcel claims (`OLandOrder.HoldsMintedToken`, applied in `MongoOLandOrderStore.Reverse` inside the transaction). The order moves to `refunded` but the parcels stay held, so the same parcel cannot be quoted and sold again while the token still exists. A refund before mint still releases the parcels. The public NFT metadata gains a `Status` attribute (`active`, `refunded` or `disputed`).
- Tests: `RefundAfterMintKeepsTheParcelHeldAndFlagsTheMetadata`, `RefundBeforeMintReleasesTheParcel` (OLand filter 66/66).
- Open: releasing the held parcels after an administrator revokes the token has no endpoint yet; it lands with H2 (OLand orders as holons), which replaces the raw Mongo store.

### 2026-12-22 (round 3): H2 is already being built on `claude/three-databases-c84c7a`

- That branch has `HolonOLandOrderStore` (orders, parcel claims and payment receipts as holons with unique-key rules) and registers it in `OLandCommerceRegistration` instead of `MongoOLandOrderStore`. Writing a second holon store here would duplicate it and conflict, so H2 is not built on `fix/billing-and-orders`.
- The two branches meet at `IOLandOrderStore`: this branch's store interface has `Reverse(id, from, to, releaseParcels)` and `OLandOrder.HoldsMintedToken` (H1), which `HolonOLandOrderStore` does not have yet. When the three-databases branch merges, its store must implement `Reverse` with the same rule: if `OLandOrder.HoldsMintedToken(order.MintState)`, set the state but keep the claims. The unit test `RefundAfterMintKeepsTheParcelHeldAndFlagsTheMetadata` runs on the fake store only, so the holon store needs its own native test for this rule.
- The raw Mongo store (`MongoOLandOrderStore`) and the `OLand.MongoDatabase` DNA key are removed by that branch, not here.
