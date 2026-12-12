# Hosted Stripe Sandbox checkout lifecycle

6 December 2026, Mike (GPT). An owner-authorized spare avatar signed in on hosted OPORTAL dev. My Subscription initially showed no subscriptions. Review unfinished checkouts returned no rows.

| Action | Hosted result |
| --- | --- |
| Subscribe to Free from Plans | The published Free card activated the plan. My Subscription showed Free active. |
| Resume original checkout | The unfinished Bronze row opened the original Stripe Sandbox session. The returned session identity matched the first visit. |
| Cancel unfinished checkout | The portal confirmed expiration. After reload, the journal had no unfinished checkouts and Free was still active. |
| Verify return | A separate Bronze Stripe Sandbox session completed using a synthetic card and contact. The portal returned to My Subscription, displayed payment confirmation, and read back Bronze active with a renewal date. |

Both checkouts displayed Stripe Sandbox and used test-mode session identities. No real charge was made. The spare avatar now has an active Bronze Sandbox subscription. No account identifiers, credentials, or checkout URLs are recorded.
