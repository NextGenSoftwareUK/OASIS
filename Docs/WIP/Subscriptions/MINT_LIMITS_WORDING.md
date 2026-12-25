# Monthly mint limits: draft wording

DRAFT. Do not publish. The limits and this wording go live together, and only once compressed minting is proven.
Written 25 December 2026 by billing builder (Claude). Owner of the switch: `SubscriptionConfig.MintLimits.Enabled` in the DNA.

## Refusal (every surface, exactly)

> NFT minting requires an active subscription. Please upgrade to a paid plan to use this feature.

## Plan table (pricing pages: websites, OPORTAL plans screen, STARNET)

| Plan | Compressed NFTs a month | Standard NFTs a month |
|---|---|---|
| Free | None | None |
| Bronze | 50 | 2 |
| Silver | 250 | 7 |
| Gold | 1,000 | 22 |
| Enterprise | By contract | By contract |

Under the table: "Allowances reset on the 1st of each month (UTC). Unused mints do not carry over."

## Founders (Founders page and Founder accounts only)

- Genesis: "750 compressed NFTs a month." If you also pay for a plan, you get the higher of the two for each limit.
- Core Builder: "An extra 250 compressed NFTs a month, on top of your plan."
- Early Supporter: "An extra 50 compressed NFTs a month, on top of your plan."

## OPORTAL (mint screens)

- Allowance line: "{left} of {limit} compressed NFTs left this month. Resets on {date}."
- No subscription: the refusal above, with a "See plans" button.
- Allowance used up: "You have used this month's mints: {used} of {limit}. They reset on {date}." with a "See plans" button.
- While minting: "Checking your allowance...", "Minting...", "Confirming on chain...", "Done".

## STARNET

- Publish or mint dialog with no subscription: the refusal above and a link to the plans.

## Subscription API (docs and SDKs)

- Plan fields: `MonthlyCompressedMints`, `MonthlyNormalMints` (returned only when the limits are on), `Currency` (GBP), `MaxStorageMB`.
- Mint errors: `MINT_LIMIT_REACHED`, `MINT_IN_PROGRESS`, `MINT_KEY_REUSED`, and the refusal above.
- Retrying: send an `Idempotency-Key`; a repeat of a finished request returns the first result and uses no more of the allowance.

## Before publishing

1. Compressed minting proven end to end on a public network.
2. The check is on every mint path and `MintLimits.Enabled` is on.
3. An allowance endpoint exists for the OPORTAL line (not built yet).
4. Unit, integration and harness tests pass against real engines in CI.
