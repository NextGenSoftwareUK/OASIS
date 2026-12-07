# HoloNET sandbox work log

Goal: a visitor with nothing installed can use every feature of https://sandbox.holonet.oasisomniverse.one against a real Holochain conductor, HyperNET included.
Design: decision E3 in [ACTIONS-FOR-DAVID.md](<../Release and Status/ACTIONS-FOR-DAVID.md>). Two modes with the same page and operations: **With WEB4** (dev WEB4 and
the conductor it already runs) and **Standalone** (its own service and conductor, no WEB4), plus a comparison of the two. No Railway service until David approves its price.

## Progress

| Part | State |
|---|---|
| Sandbox service (HoloNET repo, branch `work/sandbox-web4`) | Written. 20/20 unit tests pass. 8/9 integration tests pass against a real conductor in CI. The fix for the last one (HyperNET) is pushed, with a tenth test; no result yet |
| Standalone container | Builds and starts in CI, ready in 9.8 to 11.2 s. Idle: 341 to 417 MiB and 0.012 of a processor. It reached 1,021 MiB of its 1 GiB limit during the demos; what that is made of is being measured |
| WEB4 mode (branch `work/holonet-sandbox`) | Written. Supervisor tests 5/5; controller and on-demand tests 9/9 before the generated gRPC and GraphQL code was added. Image not built yet |
| Page with both modes and Compare | Written. Not deployed, browser check not passed yet |
| Other surfaces | gRPC, GraphQL, proto, Postman, MCP index and docs on the branch. WEB4 SDK and WEB6 MCP list are on their own branches |
| Live on dev WEB4 | Not started |
| Save through HoloNET, read the same record through WEB4 | Not started |
| Side-by-side prototype | Waiting for the session that owns it |

## Open

- Dev WEB4 needs `OASIS_SANDBOX_HOLONET=true` (not a secret). `OASIS.Sandbox.Sidecars.OnDemand` and `CQL_HOLOOASIS_LOCAL_DEMO` must be on there (not confirmed).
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
