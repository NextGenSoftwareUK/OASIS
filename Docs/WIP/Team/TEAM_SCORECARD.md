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

## Week ending 12 December 2026

Catch-up review, written on 21 December. Evidence: about 1,150 non-merge commits on Development and master (6 to 12 December), 55 merged PRs, the dated work logs, and the MASTER_ROADMAP rows read at the start and end of the week. The Claude agents were at full speed all week; the usage ceiling only bit on 14 December.

| Agent | Track | Delivered (verified) | Quality | Tests | Reliability | Rating |
|---|---|---|---|---|---|---|
| Cosmo (Claude) | COSMIC native CQL | Native CQL CI-verified 95 → 201 (denominator corrected to 233 after retirements); PostgreSQL conditional writes proven on Fly, Nile, CockroachDB and Timescale; Turso and SQLite-dialect breadth; Supabase breadth (PRs 584 to 594) | Corrected the projected counts in the log instead of over-claiming (119 → 177 → 201); X10 hosted put on hold with reasons | Real-engine native CQL jobs added for Neon, Druid, Aura, Goldsky, Holo conductors | About 255 commits, all with logs, no nudging needed; X10 hosted still open (9/13) | **Exceeds** |
| Warp (Claude) | HyperDrive and platform safety | HyperDrive 390 → 408/489 cells (137 providers); SQLite integration suite 110/110 fixed (PR 577) | Sign-up can no longer create an account when name availability cannot be checked (PR 566); one account per username and email under simultaneous sign-ups (PR 574, switch off by default); reviewed the unreviewed public manager methods (PR 562) | New unit, integration and harness projects for the Identity, AI and Maps providers; MinIO CI for AWSS3 | Clean; slower on the HyperDrive headline than the week before | **Meets** |
| Atlas (Claude) | Provider completeness | 11260 → 11380/12210 after a recount (the denominator and verdicts moved, so this is not 120 new methods); held operations and nearby lookups proven on 18 EVM providers (PRs 582, 601); ActivityPub, TheGraph and Decentraland closed out with sources | Found dead services (Zapper, Galadriel, Gelato, Livepeer Studio) and retired them instead of faking them; fixed Connext delete and 7 CI failures; a conditional S3 delete can no longer destroy a newer value | Every RequiresSetting test is now run by a workflow; plain unit runs clean | Wrote the log daily; 573 methods written but held out of done until CI proves them (honest) | **Meets** |
| Tess (Claude) | Test coverage and TestHarness | All-three test projects 174/309 → 189/308; unit projects 216 → 284/308; coverage gate passed and landed on 6 December; harness stayed 121/145 | Fixed the flaky ONODE test classes with a serial collection (PRs 598, 606); fixed the Solution Integrity gap and 4 provider test paths | Core unit tests for about a dozen helpers and managers; SQLite suite work shared with Warp | Kept the log and ledger current; split the work cleanly with Atlas | **Exceeds** |
| Mike (GPT) | OPORTAL | OPORTAL breadth actions 2365/2373 (about flat after reconciling); public releases, WEB10 session start, WEB6 image preflight and CI solution coverage restored (PRs 539 to 551) | Fixed real regressions in releases, session start and tariff tests; kept an owner-dependency list | Hosted and isolated browser receipts for each fixed action | About 50 commits, mostly steady; many were evidence docs | **Meets** |
| Mira (GPT) | Track 4 bring-your-own data | Native import registration 139 → 153/240; providers with scoped real-engine evidence 124 → 137/240 (+13) | Corrected the official-source exclusions (10 → 11) | A CI fixture per provider; reran four shared fixtures after dependency changes | About 100 commits, many tiny; steady | **Meets** |
| Sandy (GPT) | Track 9 WEB4 CQL sandbox | Qualified providers 155 → 195/226 (+40) | Fixes found while qualifying providers (proxy support, routing); the Nostr 503 retry still needs its log line and test | Each provider has API, browser, original-owner and replica checks | About 140 commits; worked through while the Claude team was running | **Exceeds** |

**Top 3:** Cosmo (+106 native CQL in a week), Tess (test inventory and a landed coverage gate), Sandy (+40 sandbox providers).

**Falling behind:** nobody is behind this week. Watch two things: Atlas's headline moved because of a recount, not new methods; Warp's HyperDrive count grew by only 18 cells and 18 providers still sit outside the HyperDrive count as non-data-stores.

**Team issues:** weekly Claude usage reached the 88% ceiling late in the week, so the Claude agents stopped on 14 December (see next week). CI runners were queued all week.

**Focus for next week:** keep the same pace while the Claude agents are held; GPT agents carry the hosted work.

## Week ending 19 December 2026

Catch-up review, written on 21 December. Evidence: about 780 non-merge commits on Development and master (13 to 19 December), only 11 merged PRs (against 55 the week before), the work logs and the MASTER_ROADMAP rows. This is a different kind of week: the Claude agents were held at the 88% usage ceiling from 14 December, so most commits are GPT agent evidence records, not shipped code.

| Agent | Track | Delivered (verified) | Quality | Tests | Reliability | Rating |
|---|---|---|---|---|---|---|
| Cosmo (Claude) | COSMIC native CQL | No change: native CQL still 201/233; PR 645 merged (retained-catalogue native tests fail instead of skipping) | Closed a silent-skip loophole | 18 commits, none after 14 December | Stopped at the usage ceiling, as ordered | **Held (not rated)** |
| Warp (Claude) | HyperDrive | Roadmap row unchanged at 408/489 during the week; the evm-native-storage CI run of 14 December passed for 16 EVM-delegating providers, logged as 456/570 on 20 December | Counted the 18 non-data-store exclusions and gave reasons | 4 commits | Stopped at the usage ceiling; the 456 figure was recorded after the week ended | **Held (not rated)** |
| Atlas (Claude) | Provider completeness | No change: 11380/12210 (the master list also quotes 11791/12122, which does not match: one of the two is stale and must be fixed) | Logged the stop at the ceiling on 14 December | Last log entry 14 December ("stopped at the 88% weekly ceiling") | Held at the ceiling | **Held (not rated)** |
| Tess (Claude) | Test coverage | Harness still 121/145; PRs 615, 625 and 629 merged (submodule branch pins, CockroachDB branch coverage, AWSS3 coverage) | Fixed a doubled-host-list bug in DNA loading, found by the coverage job | Real-engine CockroachDB tests; coverage now runs AWSOASIS, MapPlatforms and Web7 to Web10 projects | Stopped on 14 December evening with PRs 556, 632, 638, 646 and 649 still open | **Held (not rated)** |
| Mike (GPT) | OPORTAL | Breadth actions 2358/2373 (no net gain; was 2365 before the recount), 19/24 release items, 0/59 approved screens | Reconciled the inventory downward rather than over-claiming | Most of about 80 commits are evidence and owner-dependency records | Blocked on David items (Redis, Atlas, Stripe, DNS), logged correctly, but moved little code | **Needs improvement** |
| Mira (GPT) | Track 4 bring-your-own data | Native import registration 153 → 214/240 (+61); general virtual mapping 214/240; scoped real-engine evidence 137 → 212/240 (+75); cited exclusions 11 → 17 | Wrote the official exclusion links and fixture owner actions for every provider left open | New native import and mapping for Proof of Humanity, Sui zkLogin, Miden, Fhenix, Redshift and many more | Large burst on 13 December, then fewer commits | **Exceeds** |
| Sandy (GPT) | Track 9 WEB4 CQL sandbox | Historic roster 195 → 196/226; browser routing verified for 176/226 providers plus 5 identities | Separated provider routing from routing through owner copies, so the total is more honest | About 430 commits, mostly one-provider evidence docs | Never stopped, but the headline only moved by 1 | **Meets** |
| Lumen (GPT) | Track 11 STARNET store | 0/78 screens, 0/474 then 0/565 action checks; track started 14 December | Wrote the screen checklist and auth and paging diagnostics | Desktop CI 160/179 passing, 367/368 API checks | New agent; 18 doc commits | **Too early** |
| Sage (GPT) | Track 10 WEB6 sandbox | 73/75 then 72/75 desktop actions, 33/33 local layout checks; 0/11 screens | Logged the test-channel, allowance and credential dependencies | Local Chromium layout checks pass | First named Nova; 8 commits | **Too early** |
| Olly (GPT) | Track 13 OCHAIN | Design and prompt written; 0/2 stages | — | — | Not started; waits for tracks 9 to 12 | **Too early** |

**Top 3:** Mira (+61 native import registrations, +75 with real-engine evidence), Sandy (steady provider evidence, though the headline moved by 1), Tess (three coverage PRs merged before the ceiling). Few others delivered verified items this week.

**Falling behind:** Mike (flat score; blocked on owner items), and the whole Claude team (held, not by their own fault). Lumen, Sage and Olly have no verified screens yet. Gaia was added to the names table but has no commits.

**Change at the end of the week:** David dropped Mike, Sandy and Mira (GPT) around 19 to 20 December and their tracks (12, 9 and 4) were handed to Claude sessions. Their last verified figures are the ones above: Track 12 2358/2373 breadth actions and 0/59 screens; Track 9 196/226 historic; Track 4 214/240 native import registration.

**Team issues:** the 88% usage ceiling cost the team five days of Claude output (PR merges fell from 55 to 11). The weekly reset came on 20 December. CI runner queues continued. The Provider completeness total is quoted two ways on MASTER_ROADMAP.

**Focus for next week:** Claude agents resume on 20 December; each takes the dropped GPT tracks with their last verified numbers as the baseline; fix the Atlas count mismatch; no new claims without CI evidence.

## Cost per verified item (rough)

Plans cost about $6.40 a day, so about $45 a week. Verified items counted as: native CQL, HyperDrive cells, sandbox providers and import-registration providers moved. Week ending 12 December: about 178 items, about $0.25 each. Week ending 19 December: about 62 items, about $0.72 each, because the Claude plan was held.

## Cost and value (5 December 2026)

| Plan | Per month | Per day | Agents |
|---|---|---|---|
| GPT Pro | 1,700 MXN (about $90–95 USD) | about $3.10 | Mike, Mira, Sandy |
| Claude Max | $100 USD | about $3.30 | Cosmo, Warp, Atlas, Tess, plus audit sessions |

For about $6.40 a day in total, seven agents work around the clock.

- **Claude:** more verified work per day (on 4–5 December: native CQL 60 → 95/240, HyperDrive 279 → 390/489, dozens of provider methods, 65+ new test projects, security fixes), but limited by the weekly cap. It held at 96% on 5 December.
- **GPT:** runs on a separate limit, so it keeps going while Claude is held. Sandy reached 115/226 sandbox providers with 15 real code fixes.
- **Verdict:** keep both. Together they give near-continuous progress.
- **Best next spend:** a self-hosted CI runner (about $15–60 a month; see `CI-RUNNER-CAPACITY-2026-12-05` in ACTIONS-FOR-DAVID). Every agent waits on CI runners, so this speeds up both teams more than another plan would.
- **From next week:** each review adds verified items per agent and cost per verified item (plan cost per day divided by verified items per day).

## Sandy (GPT): review update, 5 December 2026

Rating moves from **Too early** to **Meets**, with **Exceeds** within reach.
- **Delivered:** 115/226 providers verified in the WEB4 CQL sandbox. Each passes the public API, a browser test as the owner, and replica identity checks.
- **Quality:** 15 real fixes, including central proxy support for fixed public sources in owned environments, which unblocked Cloudinary, Oracle, MapLibre and others. Also fixes for Holonym, SubQuery, Decentraland, Civic, Proof of Humanity, Story Protocol tariff admission, and the SEEDS and Polygon ID routing.
- **Reliability:** worked through the night while the Claude team was held; clear claims and published evidence.
- **Follow-up:** the Nostr 503 retry (d0ceaca26f) was reviewed and is acceptable: only HTTP 503, at most 2 retries, within the deadline. It still needs a log line for each retry, a unit test, and a short comment explaining why it exists.
