# Billing and usage work log

Owner: API Audit (Claude). Newest entry first. Scope: the usage ledger changes made in the December 2026 API audit
(release on definite rejection, delegated allowance, per-call reservation, 24-hour platform exposure).

## Progress

| Item | Done / total |
|---|---|
| Pull requests merged | 14/14 |

Merged: OASIS 553, 555, 557, 568; WEB6 51, 52, 53, 54, 55; Core 30, 31; STAR-ODK 26; WEB4 JS SDK 8; WEB6 JS SDK 1.

## 2026-12-08: held items refreshed after the orchestrator credential fix

WEB6 51 (f9934b98c794d82faef32f93032c9b67780b705d), OASIS 555 (a0ec6605aa57a1765976a707f2441d60550064fd) and WEB6 JS SDK 1 (545b87d0b77655f56c8817c32e32c4a18e559f76) are up to date with Development. None adds a credential path: 51 only exposes the existing orchestrator routes over gRPC, GraphQL and MCP through the REST dispatcher, which applies the route's own authorization.
Local tests on 51: WebAPI builds, UsageProtocol 2183+71, UsageRecovery 69, Web6.Core unit 197/197, MCP tools 566/566. SDK 1: 10/10.

## 2026-12-08: state on dev

Development is 3f8c8e947b024d7fc78f691aa3eba35726208787; all seven Railway statuses on it are success (WEB4 00:52 UTC).

Proven on dev (01:47 UTC, read-only):
- WEB4 /api/health healthy; WEB6 /v1/health ok.
- POST /api/subscription/usage/allowance-delegated with a well-formed grant id and no service headers: 401 SERVICE_IDENTITY_REQUIRED.
- GET /api/subscription/usage/admin/platform-exposure with no token: 401.

Not proven on dev:
- The allowance route with a valid service identity (no dev service key was used).
- That a signed-in non-admin gets 403 from the platform exposure report (no non-admin token was used; only the 401 above).
- WEB5 health: no dev WEB5 address is documented; its Railway status is success.
- A real unknown-outcome hold moving to platform exposure, and the dry run on existing holds. Tested only against CI Mongo.
- Existing production holds were not touched; `ApplyToExistingHolds` stays false.

Tested before merge:
- The merged WEB6 tree f833605c is identical to the tree tested locally and in CI run 47915118440 (without 51): WebAPI builds, UsageProtocol 2183+71, UsageRecovery 69, Web6.Core unit 193/193, MCP tools 566/566.
- CI runs: 47915098034 (WEB6 52 + 51), 47915118440 (full stack with 51).

Open:
- WEB6 51 (fc508ccae3), OASIS 555 (76c0a41d23) and WEB6 JS SDK 1 (194f328264) merged on 8 December after the orchestrator credential fix.
- web4-api version: getPlatformExposure is in no published version. Bump only as part of an approved release, after the route is in production.
- Enterprise exposure cap defaults to 50 USD; David to confirm (ACTIONS-FOR-DAVID.md, USAGE-PLATFORM-EXPOSURE-2026-12-06).
- Limits for WEB6 site and WEB6 main: new numbers still to be published.

## 2026-12-07: delivered

Release on definite rejection (Core 30, WEB6 53), delegated allowance (OASIS 553, Core 31, WEB6 54), per-call reservation (WEB6 52),
platform exposure after 24 hours with a per-user monthly cap of 25% of the plan AI budget (Free 0.25, Bronze 1, Silver 3.50, Gold 12.50 USD;
Enterprise 50 USD), late evidence recorded without charging the user, admin by-month report with a threshold warning (OASIS 557, STAR-ODK 26,
WEB4 JS SDK 8, WEB6 55). gitleaks false positive on dependency pins fixed in OASIS 568.

## 2026-12-28: settle after the reply (branch `billing/settle-after-reply`, billing release only)

Written, not compiled or tested. Core: the holon usage outbox from `chore/three-databases` merged onto current Core (plus
`RecordAttemptRejectedAsync`); the middleware saves the outcome, replies, then settles; the paused worker reports what is
waiting. Open: tests for 50 at once at the limit, a crash between reply and settling, a double retry, a slow and a failed
store; proof that a second store takes the save; the failed-request path still settles before its reply; SDK and portal
readers of the header (none found in this repository's JavaScript so far; the SDK repositories are not checked).

## 2026-12-28: pushed, and what comes next (stopped here for usage)

Pushed on `billing/settle-after-reply` (parent and Core): settle after reply, holon outbox, `OldBillingImport.cs`, test files
moved to the holon outbox, condition tests. One test run dispatched, not read: 52341458705. Nothing has compiled yet.

Required by David for this release (via the Tech Lead), not started:
1. Second store: if the current store fails, the next healthy one in the failover list takes the save and the customer gets
   the reply; no provider names; two stores never accept the same unit of a limit; a retry never charges again. Use Warp's
   shared failover and copy-back. **First** send the Tech Lead and reviewer one page: limit checks with a store down, coming
   back, and with only a slightly old copy; what can go wrong and by how much. Refuse only when no store can answer.
2. The import also moves subscription records, paid invoices, grants and app billing records; repeatable, old records
   untouched, counted and compared (found, imported, skipped, different). Live only with David's yes.
3. Prove with MongoDB, SQLite and Neo4j, each with the first store switched off mid-charge.
No further speed work.

## 28 December 2026, later

- David: no old billing data is moved. The one-off import is removed; this replaces the import items above. Founders buyers lose nothing (holon records, benefits worked out from the NFT tier).
- Store failover: one-page design sent to the Tech Lead and reviewer. Not built.
- Test run 52341458705 stopped at an outdated metering check; fixed. New run 52380461937, not read yet.
- Outage usage charges: written on a local branch against the takeover interface, not wired in or compiled.

## 28 December 2026, billing builder

- Main line build fix (93c8c5f29f): unused security ledger kinds removed, name-only ledger kind completed. CI run 52398280798 dispatched, not read yet.
- BILL-1: the old lease branch is not merged (two separate ledger ports). Lease sizing rules and their tests ported; the rest waits for review of BILLING_BLOCK_LEASE_PORT.md (the usage outbox now writes on every request, so leased requests must skip it).

## 28 December 2026: block lease ledger ported (BILL-1)

- Ported the lease ledger, the lease node, the database clock (Core e6e1abbb, MongoOASIS), the block settlement ledger kind, the reconciler change and the native tests onto `billing/settle-after-reply`. Not wired into request authorisation.
- Not compiled or tested locally (no builds on this PC); CI not yet read.
- Open: design answers from review, then request wiring and the size and growth measurement.

## 28 December 2026: readers of the settlement header

- Checked the local clones under `C:\Source` (excluding C#, Markdown and minified files) for code that depends on `X-OASIS-Usage-Settlement`. No SDK or portal match. Our-World `Scripts/Invoke-DevCompatibilityAudit.ps1` only records the value.
- **To change with the billing release, not before** (production still sends `settled`): Web6Site `api.html` (header table) and `sdk.html` (example response) say `settled`; the new value on a normal reply is `pending`.

- 28 Dec 2026 (billing builder): BILL-1 rules fixes pushed (aa8ec1e08c, not yet compiled). Wiring paused: almost nothing is leasable under the review conditions; see BILLING_BLOCK_LEASE_PORT.md.
- 28 Dec 22:40Z (billing builder): CI run 52398997922 failed to build WEB4. The WIP port had copied store changes from the three-database work (access log, seal, purge, sandbox import) whose classes are not on this branch; restored them and added a missing using (bfa6af3db2). Run 52401151856 dispatched, result not yet read. Those three stores and sandbox import still need their holon versions from that separate work.
- 28 Dec (billing builder): block leases not adopted (Tech Lead). Lease code removed from billing/settle-after-reply; kept on claude/billing-block-leases-ported (fc6bb7acf5). BILL-1 stays open: next, measure one keyed charge in CI, then cut the biggest costs.
- 28 Dec (billing builder): added KeyedChargeCostNativeTests and the billing-charge-cost workflow (BILL-1 baseline: commands, documents, bytes, p50/p95 per phase, then 10 and 50 concurrent for one customer). Numbers awaiting the CI run.
