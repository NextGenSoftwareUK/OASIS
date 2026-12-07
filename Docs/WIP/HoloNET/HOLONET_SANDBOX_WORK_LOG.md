# HoloNET sandbox work log

Goal: a visitor with nothing installed can use every feature of https://sandbox.holonet.oasisomniverse.one against a real Holochain conductor, HyperNET included.
Design: decision E3 in [ACTIONS-FOR-DAVID.md](<../Release and Status/ACTIONS-FOR-DAVID.md>). Two modes with the same page and operations: **With WEB4** (dev WEB4 and
the conductor it already runs) and **Standalone** (its own service and conductor, no WEB4), plus a comparison of the two. No Railway service until David approves its price.

## Progress

| Part | State |
|---|---|
| Sandbox service (HoloNET repo, branch `work/sandbox-web4`) | Written, with on-demand start and stop. 33/33 unit tests pass. On `53c23543` all four CI jobs pass. On `316e9f2e` three pass and the shared-conductor job failed once on a fault in the published HoloNET client (below) |
| Standalone container | Builds and starts in CI, ready in 9.8 to 11.2 s. Asleep 60 to 64 MiB, awake and idle about 420 to 450 MiB, highest 1,793 MiB with 12 agents and the file cache |
| WEB4 mode (branch `work/holonet-sandbox`) | Written. Supervisor tests 6/6. Image not built yet |
| Page with both modes and Compare | Browser check 2/2 (desktop and phone) on the standalone container, `53c23543`. Two page faults found in its screenshots are fixed in `316e9f2e`, no CI result yet. Not deployed |
| Other surfaces | gRPC, GraphQL, proto, Postman, MCP index and docs on the branch. WEB4 SDK and WEB6 MCP list are on their own branches |
| Live on dev WEB4 | Not started |
| Save through HoloNET, read the same record through WEB4 | Written on every surface (`POST /api/sandbox/holonet/records`). Not yet shown on a real WEB4 conductor |
| Side-by-side prototype | Waiting for the session that owns it |

## Open

- Dev WEB4 needs `OASIS_SANDBOX_HOLONET=true` (not a secret). The Tech Lead sets it once the evidence is in. They read the rest on dev: `Sidecars.OnDemand`, `CQL_HOLOOASIS_LOCAL_DEMO__Enabled` and `__UseBootLoader` are all true.
- Not shown yet on WEB4's live conductor: visitor writes, HyperNET, and the effect on WEB4's memory and processor time.
- The standalone service needs David's approval of the monthly price first.
- Several visitors in one HyperNET zone, and the prototype, stay off the public site until their owner clears them.

## 2026-12-07

- **What worked before:** the page answered 200, but its service address did not resolve, so nothing on it worked. Dev WEB4 was healthy and `POST /api/sandbox/session` worked.
- **A conductor does start on dev WEB4:** one HoloOASIS query returned 3 real rows. The first call took 195.7 s, the next two 1.6 s and 1.8 s.
- **First design, replaced the same day:** a second, temporary conductor beside WEB4. The two-mode decision uses WEB4's existing conductor instead and adds the standalone mode.
- **Faults found in the old service and fixed:** a demo that timed out freed its place while still running; a failed clean-up forgot the visitor's keys; one hung conductor call blocked everyone; demo failures were shown as normal output.
- **First run on a real conductor (0/7):** Holochain 0.7.1 stops when its relay address is plain `http`. Fixed with `https` addresses.
- **Next run (7/9):** reading a visitor's saved data answered 200 with an empty body, because the route's lambda was taken as a plain request handler and its result thrown away: fixed. HyperNET players joined, but no player was seen moving by another.
- **HyperNET cause:** agents' signals go through a relay even on one conductor, and the standalone conductor had none. The same build delivered 18/18 messages on a conductor with WEB4's network settings (one-way median 16.4 ms, round trip median 45.1 ms, CI runner) and 0/18 without a relay. The standalone service now runs Holochain's own relay on loopback.
- **Also found in that run and fixed:** two visitors running the API demo at once collided on the agent's source chain (it now takes its turn); loads came from HoloNET's memory, 0.01 ms, so the comparison and "your data" did not read Holochain (they do now); the browser check could not install a browser on the newest runner image.
- **Docs:** the entry that asked David to deploy a service and add DNS is corrected, with E3 and E5 (Development `7c6962fffc` and `3c7273c4ec`, master `92a9bceee2` and `16f9c7802d`).
- **Run on `07b2666e` (9/10 integration tests):** HyperNET passed standalone, 18/18 messages. The tenth failed because two test classes used HoloNET's one static API client one after the other; fixed, no result yet.
- **Memory problem found by repeating runs:** two visitors each running 6 players over and over. All messages arrived in the first 3 rounds (30/30 each), the conductor grew from 1.2 to about 3 GiB, and in round 4 it refused new agents. Every run installed and removed an app per player, and the conductor does not give that memory back. Demos and players now borrow from a fixed set of at most 12 agents that stay installed and connected, and installs take turns (two at once had failed with "database is locked"). Not re-measured yet.
- **Conductor killed in that run:** the sandbox service stopped itself after 14 s, as designed for WEB4 mode.
- **David's decision: nothing Holochain runs until it is needed, and it stops after 10 minutes without use.** Standalone: `OnDemand.cs` starts the relay, conductor and agents on the first action and stops them after 10 idle minutes; opening the page, reloading it while asleep, status requests and the service's own checks do not start it or keep it awake. Unit tests 27/27; the real start, stop, crash and memory cycles are in CI, no result yet.
- **WEB4 mode uses WEB4's own on-demand sidecars.** The sandbox stops after 10 minutes, or sooner if `IdleMinutes` is lower. The conductor keeps the shared `IdleMinutes` and now also waits until the sandbox has stopped. The status gives how long the last start took.
- **Fixed in WEB4's on-demand conductor:** a crashed one counted as running while anyone kept using it; a caller who left could cancel a start others were waiting for; replication and sandbox clean-up could be cut off by an idle stop (they now hold it open without waking it or keeping it awake). The last two were found with Cosmo (Claude).
- **Open, Cosmo (Claude):** the CQL Playground gives up after 15 to 35 s, so a first HoloOASIS query on a sleeping conductor (about 115 s on dev) looks like a timeout. It can read the new status fields.
- **Page:** it was 88 px wider than a phone screen because of one long command; fixed and checked at 375 px on every tab.
- **Run on `e3133846` (on demand, agents reused):** with the same agents the conductor stayed at 1,512 to 1,518 MiB over 12 runs of 6 players, all 30/30 messages each, one-way medians 22 to 36 ms. It had grown from 893 MiB while the last agents were installed. So it grows with each agent, about 90 MiB, and not with runs or messages. That is one series on one machine; the new `memory` job in CI changes players, runs and simultaneous runs one at a time.
- **Failed in that run:** 1/2 visitors finished, because the conductor answered "database is locked" (SQLite code 517) to one install, and the same again to a connection in the repeated runs. Installs already take turns, so the other write is the conductor's own. The sandbox now makes that change again, up to 6 times, for that code only. The crash test also failed, because it saved before the killed conductor had exited; the test now waits for that.
- **One demo at a time beside WEB4:** at most 6 agents instead of 12. Standalone keeps 2 at a time.
- **Hard limit on the conductor:** WEB4 stops it above 1,200 MB (`CQL_HOLOOASIS_LOCAL_DEMO__MemoryLimitMb`), standalone above 2,000 MB (`SANDBOX_CONDUCTOR_MEMORY_MB`), and the next use starts a fresh one. Both figures are first guesses until the measurements are in. WEB4 unit tests: 45 passed, 0 failed, 2 skipped (they need a real conductor).
- **While WEB4 itself sleeps** (Railway's app sleeping is on for dev), the page now waits up to 2 minutes for it.
- **Image test** (`Scripts/Sandbox/qualify_holonet_web4.sh`, not run yet): the real WEB4 image with 3 GB, 670 MB held as a stand-in for the other sidecars, runs repeated until memory is flat, total peak, conductor killed, container out of memory, conductor over its limit, sandbox turned off.
- **What makes the conductor grow (`memory` job on `01dbeec2`, one conductor):** 356 MiB with no players; 20 runs of 2 players, flat at 589 to 590 MiB; then 20 runs of 6 players, 938 to 1,000 MiB; then 20 more runs of 2 players, 939 to 943 MiB. So about 100 MiB for each agent, and nothing for more runs or messages. Beside WEB4 (6 agents) the conductor stayed at 941 to 947 MiB over the repeated runs.
- **Start and stop on demand, standalone (`e3133846`, idle time 1 minute in the test):** 10 MiB before first use and no conductor process; four cycles of asleep (60 to 64 MiB, no conductor process) and awake (422 to 447 MiB); the first answer took 9.4 to 9.8 s each time. No memory kill.
- **Two faults in the longer runs on `01dbeec2`, fixed:** the retry for "database is locked" never ran, because HoloNET throws that error instead of returning it; and with one demo place a waiting visitor could be refused every time, so visitors now queue for up to 20 s in order.
- **Save with HoloNET, read with WEB4:** the sandbox saves a holon with a new id, and WEB4 reads that id with its own HoloOASIS provider on the sandbox's app. REST, gRPC, GraphQL, Postman, SDK (`c278ad8`), WEB6 MCP routes (`30e9551`), docs and the page. The image test runs it.
- **Prototype:** its session got the memory figures. Running it beside WEB4 depends on the image test, because its 6 agents and the sandbox's 6 would go over the conductor's limit together.
- **Second memory series (`a13ee73a`, another machine):** 379 MiB with no players, about 582 after 20 runs of 2 players, 923 to 926 over 20 runs of 6 players, about 930 over 20 more runs of 2 players. Same result as the first. Both series then stopped in the part with two 6-player runs at once, on a locked database, so that part has no figures yet.
- **"Database is locked" again:** the retry matched SQLite code 517 only and the conductor also answers code 5. It now matches the message, returned or thrown (`53c23543`).
- **Development merged into the branch,** so the image test covers what would ship. The generated gRPC, GraphQL, proto and Postman files were regenerated on top of Development's. The harness now deletes its own demo avatar with the new `DELETE /api/sandbox/session`.
- **Merged code checked:** branch at `b3a536da89`; WEB4 sandbox tests 116 passed, 0 failed, 15 skipped (they need a real engine or account). Image test started on it: run 47767708296, no result yet.
- **Ready to land after the endpoints are on Development:** WEB4 SDK `b57e4f1` (merged with `main`, 22/22 tests), WEB6 MCP routes `50a0255` (merged with WEB6 Development) and the public page (`ed7aef0`, local only). The sandbox README now has the record feature (`0ee46003`).
- **Prototype:** its session now keeps the same 6 players between runs. If the image test leaves too little room, it runs live in standalone mode only, with a replay beside WEB4.
- **First full pass in CI (`53c23543`):** two visitors finished everything standalone and on a shared conductor. Shared conductor with 6 agents: 24/24 runs of 6 players, 30/30 messages each, and 1,034 to 1,040 MiB (resident size) over the runs. Standalone with 12 agents: the conductor stayed at 1,420 to 1,424 MiB, highest for the container 1,793 MiB with the file cache, no memory kill. Four sleep cycles: 57 to 61 MiB asleep with no conductor process, 420 to 449 MiB awake, first answer after 6.1 to 6.4 s.
- **Two page faults seen in the screenshots, fixed in `316e9f2e`:** Compare's "Read your data" row never reached Holochain for a visitor with no keys (2.3 ms, the web request only), so it now saves 100 characters and is called "Save, from this browser and back"; and table headings broke inside words on a phone.
- **Keeping the conductor's files between starts:** not done standalone. It starts in about 6 to 10 s, and visitors are told everything is deleted when it stops. WEB4's conductor already keeps its app; the image test times its later starts.
- **Image test restarted before it got a runner** (run 47767708296 cancelled after 35 minutes in the queue, now run 47772616942 on `57b8aad06d`): reading its script again found that a closed pipe could have ended it part way, and that it could have followed a wrapper instead of WEB4's own process.
- **Memory job passed (`53c23543`, 140 runs, one conductor, RssAnon):** 386 MiB with no players, 573 to 574 with 2, 989 to 991 with 6, 1,705 to 1,720 with 12 (two 6-player runs at once; it rose 15 MiB over 80 runs). Whole standalone service at that peak: about 1,920 MiB. The peak and a price range were sent to the Tech Lead: about $2 a month at 1 hour of use a day, $6 at 6 hours, $60 if it ran at its peak all month. No service created.
- **Fault in the published HoloNET client 4.6.2, not fixed yet:** in one 6-player run on `316e9f2e`, `CallZomeFunctionAsync` failed with "Operations that change non-concurrent collections must have exclusive access". `HoloNETClientAppBase` and `HoloNETClientBase` keep their per-request lookups in plain `Dictionary` and `List` fields, so parallel calls on one client can corrupt them. The sandbox uses the published packages, so a fix reaches it only with a new HoloNET release.

### Where to resume (stopped 2026-12-07 for a reboot of David's PC; start again only when the Tech Lead says so)

1. Read the WEB4 image test, run 47772616942 (`57b8aad06d`), which carries on in CI. Its image build should take 13 to 22 minutes; the rest is repeated runs, so the "about 4 hours" in the workflow is too high.
2. Make the short image test the Tech Lead asked for: the same 3 GB limit, fewer runs and one sleep cycle, the conductor kill, out of memory and the limit, well under an hour. Keep the long one as a single final soak (`Scripts/Sandbox/qualify_holonet_web4.sh`, `qualify-web4-sidecars.yml`).
3. Fix the client fault in the HoloNET repo (worktree `C:/Source/HoloNET-sandbox-work`, branch `work/sandbox-web4`, pushed at `316e9f2e`): thread-safe lookups in both base classes and the admin client, with a test of parallel calls. The prototype's session was told and asked whether its branch changes the same files.
4. Look at the phone screenshot of CI run 47769943559 for the table headings.
5. Then: evidence for checks 2 and 3 to the Tech Lead, the batch onto Development, the SDK (`b57e4f1`) and WEB6 (`50a0255`) branches, the public page (`e360e83`, local branch `work/two-modes` in `C:/Source/HoloNETSandboxWebsite`, not pushed), and the live checks.
