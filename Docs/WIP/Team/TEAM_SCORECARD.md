# Team scorecard and performance reviews

The Tech Lead keeps this up to date. There is one review per agent each week, scored on verified results, not on activity.

## How agents are scored

| Metric | What counts | What doesn't count |
|---|---|---|
| **Delivered** | Roadmap items moved to done: CI passed, and the done/total row is updated | Claims, commits, local-only runs |
| **Quality** | Bugs found and fixed; regressions caused (minus); fixes needed after review (minus) | Bugs noted but left unfixed |
| **Tests** | New unit, integration and harness tests that pass in CI; coverage gained | Tests that skip silently or use mocks |
| **Reliability** | Works without being nudged; cleans up after itself; follows the rules (CI first, no `gh` polling, no PowerShell) | — |
| **Communication** | Clear done/total reports, accurate claims, work logs and handovers kept up to date | Over-claiming |

Ratings: **Exceeds**, **Meets** or **Needs improvement**, each with a one-line reason.

## Week ending 5 December 2026: first review

This was a partial week (the team restarted on 4 December). Figures are the agents' own reports, checked against git where possible.

| Agent | Track | Delivered (verified) | Quality | Tests | Reliability | Rating |
|---|---|---|---|---|---|---|
| Cosmo (Claude) | COSMIC native CQL | 60 → 62/240 (Garnet, IPFS); 16+ workflows waiting for CI | Fixed 4 failing workflows; fixed machine-specific paths in ENS, Akash and Eclipse | CQL matrices for 12 public chains and 14 public services | Stalled while waiting for CI until told to keep going | **Meets** |
| Warp (Claude) | HyperDrive | Every HyperDrive test wired to CI; 3 of 4 failing jobs fixed (reruns pending) | Fixed 10 fake-success provider bugs | 38 new provider test projects, all passing | Took on extra work unprompted; clean | **Exceeds** |
| Atlas (Claude) | Provider completeness | 11153/11693 after the recount; TFChain, Connext and ChainLink verified in CI | Found services that no longer exist (PLAN endpoints, Ready Player Me); Moralis test referenced the wrong project | Each new method has a CI end-to-end job | Often ended turns waiting for CI | **Meets** |
| Tess (Claude) | TestHarness, then coverage | Harness 118 → 121/145; test inventory finished (174/309 with all three kinds) | Pushed WEB10 tests without running them, then fixed them | Coverage gate built; WEB7–WEB10 Core and zkPass unit tests | Flagged the GitHub API limit early; cleaned up 2.3 GB | **Exceeds** |
| Mike (GPT) | OPORTAL | 13 OPORTAL-JS fixes (downloads, dead links, popups, Swagger links) | Not yet reviewed | Not yet reviewed | Steady output | **Meets** (provisional) |
| Mira (GPT) | Track 4 bring-your-own data | About 6 import and mapping items claimed, none verified as done yet | — | — | Many small claim commits | **Too early** |
| Sandy (GPT) | Track 9 WEB4 CQL sandbox | Sandbox evidence published; 4 chains being qualified | — | — | Many small claim commits | **Too early** |

**Team issues this week:** two stalls on GitHub (the API limit was used up by polling loops; CI runner queue), now covered by a rule. Docker was installed and is a last resort only.

**Focus for next week:** turn claims into verified done/total; no turn ends just to wait for CI; first coverage baseline published.
