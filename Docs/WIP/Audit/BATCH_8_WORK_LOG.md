# Batch 8 work log

## 2026-12-24 - Release readiness and staging database (Claude)

- Release readiness file updated: known CI fixes, the `OASIS_WEB6_BASE_URL` variable to add, review status per pull request.
- Staging database: owner steps added (`STAGING-DATABASE-2026-12-24` in ACTIONS-FOR-DAVID). Draft pull requests 812 (database name script, dry run passed) and 811 (start only on the primary storage provider, WEB4); merge 812 with 813. Nothing applied.
- Open: CI on 796, 811, 812; leaderboard tests queued behind a build hold; 640, 648, 650, 668, 691 not green; 811 covers WEB4 only.
