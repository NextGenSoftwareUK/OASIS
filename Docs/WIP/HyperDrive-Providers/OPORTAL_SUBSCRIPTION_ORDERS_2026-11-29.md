# OPORTAL subscription Orders

[Isolated Startup run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46295585817) passed with shipping WEB4 and OPORTAL `ba9951fc4e`. The browser opened Orders under Account & Settings and displayed the stored invoice description and GBP 9 paid. WEB4 returned exactly the owned invoice with the expected currency, amount and status. A separate authenticated avatar received an empty order list. Normal Close and all five cleanup checks passed.

Artifact 15324336180 (3885 bytes, `sha256:f4e9bb6b0af47c2d5283f919647c172b703631aa0b2380cc7021d523ac03fe9e`). The fixture seeded one native MongoDB order projection. Stripe invoice creation and download, payments and hosted verification remain open.

## Token renewal, 30 November

Orders now resumes a pending read when the visible subscription panel receives a renewed token. The focused regression reproduced the stuck loading state on the previous source and passed on OPORTAL dev commit [18b81e97](https://github.com/NextGenSoftwareUK/OPORTAL-JS/commit/18b81e979da5599396940373380d1756373d2f5f). It verifies one replacement read, ignores a repeat event with the same token, and suppresses the prior response. Preview deployment 8172671855 served the exact committed asset (SHA-256 877912277414a29bc3241c54cb8bfeefe4fb3f9a5b47ccfa64d697ffbb5daf8e). Live browser renewal acceptance remains open.

Usage (OPORTAL dev ec4eb292) and My Subscriptions (af88f16e) now resume on token renewal. Focused regressions reproduced the previous loading failure and passed with the fixes. Preview deployments 8172864022 and 8173164126 served the exact committed scripts. [Isolated native Orders renewal](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46473488144) remains open.
