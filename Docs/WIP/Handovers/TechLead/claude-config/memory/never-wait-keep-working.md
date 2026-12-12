---
name: never-wait-keep-working
description: Sessions must never stop and wait for David or another session; log the blocker and move to the next roadmap item
metadata:
  node_type: memory
  type: feedback
  originSessionId: 90f1dde4-e101-4ac5-8c00-d4786bbfff76
  modified: 2026-11-24T20:04:35.160Z
---

Never stop and wait for David or for another session. When something is blocked (a missing key, a decision, another session's work), write the blocker down in one line and go straight on to the next open item in the roadmap. Pass this rule on to every side session I start or nudge.

**Why:** The roadmap is huge (OPORTAL, CQL/COSMIC ORM, HyperDrive/providers), and idle sessions waste time. David said "we cant afford to ever stop and wait for me or another session".

**How to apply:** Do not end a turn just to report or to wait. When a linked session goes idle with work left, nudge it back to work and suggest /loop with no interval.

Also (2026-11-25): merge and push to Development/master at most once every 30 minutes, as one batch. Claims go on the `claims` branch with `[skip ci]`. Never push just to retrigger CI. **Why:** per-item pushes flooded the Railway deploys and the GitHub Actions queue (Free plan).
