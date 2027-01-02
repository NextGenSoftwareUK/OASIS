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

### Evening, 24 December 2026 (Tech Lead (Claude))

**Live maintenance releases**

| Service | Commit | Result |
|---|---|---|
| WEB6 | `b593f97805` (branch `release/2026-12-24-web6`) | Live, healthy; 661/661 MCP tests. Previous version `7ab762c5db` |
| WEB4 | `685ff9ce3e` (branch `release/2026-12-24-web4`) | Live, healthy; Core 6,035 and WEB4 1,651 unit tests passed, 0 failed, 165 WEB4 tests skipped. Previous version `7ab762c5db` |
| WEB5 | `1c0508287c` | Built, 126/126 own tests; database tests still to run |
| WEB6, second | `dcf262109b` | Building |
| WEB4, second | `ca7b6347d8` | Written; build and database tests next |
| WEB7 to WEB10 | `3e3a9a7b52` | Written; last in the build order |

WEB4 and WEB6 stay on HyperDrive V2; do not switch any service to Legacy, including as a rollback.

**Merged:** OASIS#824 (provider tests run nightly after a shared pin change), STAR-ODK#65, OASIS-WEB6#81, OASIS-API-Core#91.

**Development:** OASIS#831 is at `92cdb995e3` with its checks queued. Two save-holon timeouts and one hanging WEB7 test are still unexplained. #827, #828, #738, #773, #775, #814 and #835 wait for it.

**PC:** six crashes on 24 December, the last at 21:23. One local build at a time, low priority; the shared queue is paused and only the release builds run.

**Open**
- WEB5, second WEB6, second WEB4 and WEB7 to WEB10 releases, in that order.
- Bring each live release back to master and Development.
- The GitHub billing payment blocks checks on the private repos.

## 1 January 2027 (Tech Lead (Claude))

- OASIS work resumed. WEB5 `a0cd13c859` is live and healthy; roll back to `18cab08120`.
- Worktrees cut from 27 to 15, old job folders removed, disk space back to 219 GB free.
- GitHub queue cut from 299 runs to under 20: checks of pull requests that were already merged were cancelled, with David's yes.
- Load balancing is off in all 24 DNA copies, matching live. The C# default is still on; it changes with the HyperDrive settings branch.
- `set_dna_value.py` accepts comma-separated provider lists and can remove a provider (5/5 tests).
- Open: PR 842 is being joined with Development again; the STARNET store work on `work/lumen-track11` (draft PR 1061) merges after it; HoloNET 0.7.3 packages wait for the client tests and the package check.

### Evening, 1 January 2027 (Tech Lead (Claude))

- PR 842 is merged into Development (`19b760e6b8`) and passed its check on the dev service. It is not live yet.
- HoloNET 4.6.7 (77 packages) and Libraries 2.0.6 (6 packages) are published; all 83 confirmed on NuGet. The three HoloNET sites are updated and live. PR 1062 moves Development to 4.6.7 and waits for CI. Nothing is released from master until OASIS has been built and tested on 4.6.7.
- Worktrees: 3 OASIS ones remain (security builder, HyperDrive, and one shared by the test fixes and HoloNET). 22 old ones in the SDK and website repos are gone; their branches are kept. Each removed folder was checked for unsaved work first.
- Windows Temp cut from 17 GB to 0.3 GB. C: has about 237 GB free. Four empty folders cannot be deleted because of file-system damage.
- HyperDrive release candidate `d94e4a2cc3` is in its full test run.
- Daily download snapshots had been skipped since 30 December because of the pause; they are running again.
- Open: HyperDrive release, maintenance releases for WEB4 to WEB6, leftover test failures on Development, billing speed (written, not tested), deep audit.
- Download dashboard, counts and the public downloads page refreshed: 876,903 in total. The page had to be deployed by hand; the push to main did not start a production deployment.
- Owners of tracks 9, 10 and 12 corrected in AGENTS.md and the roadmap; master now has the current test coverage inventory. Track 4 still names Mira (GPT); its owner is unconfirmed.
