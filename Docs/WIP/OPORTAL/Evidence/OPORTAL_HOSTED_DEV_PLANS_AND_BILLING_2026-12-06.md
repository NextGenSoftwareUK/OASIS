# Hosted development Plans and billing

6 December 2026, Mike (GPT). OPORTAL dev used the owner-authorized account and the hosted development APIs. David confirmed dev uses a separate Atlas database from live. Tests used the portal and its APIs without any direct database connection. Shipping client: OPORTAL-JS dev `7ba59a1b`. Manual hosted browser checks ran on Windows in the background. The initial catalogue, invoice and billing handoff checks did not change the subscription.

| Exact action | Verified result |
| --- | --- |
| Read published plan prices | Native sign-in opened Plans. Free, Bronze, Silver, Gold and Enterprise rendered. Bronze displayed £9.00/month, Silver £29.00/month and Gold £99.00/month. Enterprise showed Contact Sales. |
| Manage billing | My Subscription loaded the active Bronze plan. Manage billing opened `https://billing.stripe.com`, labelled OASIS sandbox and Sandbox. The portal displayed the current subscription and invoice history. Return to OASIS sandbox reopened My Subscription on the dev portal. |
| View invoice | Orders loaded the existing invoice. View invoice opened `https://invoice.stripe.com` in a new tab. The invoice displayed OASIS sandbox, Sandbox and Invoice paid. |

Invoice PDF linked to `https://pay.stripe.com`. The initial new-tab action produced no download event attached to the source tab. A focused revisit opened the exact provider-generated URL from the same shipping Orders link in the observed tab. The browser emitted a download event with a .pdf file. No payment was submitted, and the account-scoped document URL and filename are omitted.

The initial read-only checks preserved Bronze. The plan changes and cancellation below used Stripe Sandbox. [Public catalogue](OPORTAL_HOSTED_PUBLIC_STRIPE_CATALOGUE_2026-12-06.md)

## Silver upgrade preview

Silver Subscribe opened the sandbox billing portal on the existing Bronze plan. Update subscription listed Silver at £29/month and Gold at £99/month. Selecting Silver and continuing reached the Stripe confirmation for Silver at £29.00 with an amount-due section. WEB4 sends active paid subscriptions to its general portal session, which explains why Silver had to be selected again. Confirmation and persisted WEB4 readback remain open.

## Persisted Silver and Bronze plan switches

The owner-authorized dev account began on Bronze. Silver Subscribe opened Stripe Sandbox. Update subscription, Select Silver, Continue and Confirm changed the current subscription to Silver, with one simulated proration invoice. Returning to the dev My Subscription tab showed Silver and active from WEB4. The Bronze Subscribe control opened the same sandbox workflow. Selecting Bronze and confirming showed Bronze current, with £0.00 due today. After returning, WEB4 My Subscription showed Bronze active. The original tier was restored. These checks cover existing paid sandbox plan switches. New-session checkout return remains open.

Gold Subscribe opened Stripe Sandbox from the active Bronze account. Update subscription, Select Gold, Continue and Confirm produced the active Gold plan and a simulated paid proration invoice. My Subscription showed Gold active after returning from Stripe. The Bronze flow then restored the original tier and a fresh My Subscription read showed Bronze active. No real payments were submitted.

## Period-end cancellation and restoration

Manage billing opened the labelled Stripe Sandbox. Cancel subscription showed that access continued until period end, and confirmation showed Cancels Jan 4, 2027 and the reversal control. Dev My Subscription returned Bronze active with Ends. Don’t cancel subscription and Renew subscription removed the cancellation. Dev My Subscription read back Bronze active with Renews. Stripe displayed Jan 4 while the portal printed 03/01/2027. The action verified the persisted cancellation and restoration flags. A follow-up authenticated WEB4 read returned the exact renewal instant 4 January at 03:27 UTC. In Cancún it is 3 January at 22:27, reproducing the OPORTAL calendar day. London displays 4 January, as shown by Stripe. Both dates represent the same renewal instant. The native cancel-at-period-end flag was false after restoration.
