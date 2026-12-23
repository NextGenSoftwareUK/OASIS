# Subscriber remaining action coverage

6 December 2026, Mike (GPT). The live inventory contains 66 distinct Subscription actions, with 61 accepted and 5 open. The personal and app overage consent controls passed in hosted dev and both settings were restored. [Personal consent](OPORTAL_HOSTED_PERSONAL_OVERAGE_CONSENT_2026-12-06.md) [App consent](OPORTAL_HOSTED_APP_OVERAGE_CONSENT_2026-12-06.md) The historical Plans readiness run read the active Free subscription after native authentication. That result is already represented by Read subscription. Signed-in dev Plans and Manage billing both passed in the hosted browser. [Hosted browser evidence](OPORTAL_HOSTED_DEV_PLANS_AND_BILLING_2026-12-06.md) [Historical Plans readiness](../OPORTAL_PLAN_READINESS_2026-12-01.md) [Exact Plans browser evidence](OPORTAL_NATIVE_SUBSCRIPTION_PLANS_TAB_2026-12-06.md)

| Open area | Count | Exact actions |
| --- | ---: | --- |
| Personal Stripe Sandbox invoices | 2 | Retry this invoice · View or pay Stripe invoice |
| App Stripe Sandbox invoices | 2 | View app statement invoice (when available) · Retry app invoice (for a recoverable statement) |
| Desktop Enterprise mail draft | 1 | Enterprise Contact Sales |

The isolated no-charge and retry runs confirmed the original request identities and empty statements. [Personal billing Retry](OPORTAL_NATIVE_PERSONAL_BILLING_RETRY_2026-12-06.md) [App billing no-charge result](OPORTAL_NATIVE_APP_EMPTY_MONTH_BILLING_2026-12-06.md) [Owner actions](../../Release%20and%20Status/ACTIONS-FOR-DAVID.md)

The owner-authorized dev account was checked through the actual WEB4 read routes. Personal overage statements returned HTTP 200 with zero rows. App Owner Apps returned HTTP 200 with zero owned apps. Existing paid subscription orders use a separate invoice path. The personal and application overage invoice actions still need identified owned test fixtures. No billing settings or statements were changed.

Fixture order follows the native WEB4 checkout controller. An active paid Stripe subscription routes to billing management before plan activation or session creation. A pending checkout journal entry also blocks both actions. Free activation writes an active subscription directly without Stripe. A single approved avatar can therefore cover all four controls by activating Free, opening and cancelling its first Sandbox checkout, then completing a separate Sandbox checkout and rereading the paid plan after return.

The four hosted checkout controls are verified on a spare dev avatar. [Stripe Sandbox checkout receipt](OPORTAL_HOSTED_STRIPE_SANDBOX_CHECKOUT_2026-12-06.md)

The spare Sandbox Bronze avatar also showed US$0.00 incurred and US$0.00 reserved overage in the hosted Usage panel. Orders showed a separate Stripe subscription invoice. Usage offered no eligible personal invoice and displayed no Your apps section. That section needs an owned app. This browser check did not change consent, caps or statements.

A third owner-authorized dev avatar also authenticated successfully. The actual WEB4 personal statements and owned-app read routes both returned HTTP 200 with zero rows. Its identity and credentials are omitted. Existing accounts still do not supply any eligible invoice.

The current subscription protocol CI exercises Stripe receipt parsing from supplied JSON and reconciliation against its local test ledger. The Railway helper validates test-mode webhook configuration. Neither path supplies owned personal or app overage invoices for the four remaining shipping invoice actions. The ordinary subscription checkout and invoice download receipts cover their own actions.

13 December 2026, Mike (GPT). Signed-in dev WEB4 returned HTTP 200 with zero personal overage statements and zero active owned billing apps for the approved account. No invoice view or retry could be exercised with this account. No billing action was submitted.

Two additional authorized spare accounts signed in and each returned zero personal overage statements and zero owned billing apps. The third spare did not return a signed-in session. No existing invoice fixture was available among the accounts successfully checked.
