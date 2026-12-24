# Tech Lead work log

## 24 December 2026

**Founders is live and sales are open.**

| Step | Result |
|---|---|
| Release commit | `7ab762c5db`, reviewed and cleared |
| Mint proof, set up as production | 23/23 checks on a private Solana network, two identical builds |
| Production WEB6 and WEB4 | Deployed, healthy, minting refused without a valid sign-in |
| Founders site | PR 9 (mint fix) and PR 16 (open sales) merged; 265/265 tests from a clean install |
| Live shop | Open, mint account accepted by production, payment job answers without errors |

Not proven: a purchase by a real buyer on the live site, and the payment job reading live history (no order needed it).

**Also fixed**
- The Founders test workflow never installed packages, so two tests could not run on GitHub.
- The build queue's worktree cleaner judged a folder idle by git state only and deleted a finished build. It now removes nothing during a release and keeps folders with files changed in the last 3 hours. OASIS PR 766 must take this version.
- 73 superseded GitHub runs cancelled.

**Open**
- Merge the release back to master and Development, with its pinned submodules.
- Founders follow-ups: send the compressed flag explicitly, port PR 9 to the dev branch, retry stuck paid orders.
- Billing on holons: 1/9 areas. The foundation compiles and its database tests pass; the speed test is running.
- The PC crashed twice; see LAPTOP-CRASHES in ACTIONS-FOR-DAVID.
