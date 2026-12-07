# HoloNET sandbox work log

Goal: a visitor with nothing installed can use every feature of https://sandbox.holonet.oasisomniverse.one against a real Holochain conductor, HyperNET included.
Design: decision E3 in [ACTIONS-FOR-DAVID.md](<../Release and Status/ACTIONS-FOR-DAVID.md>) (the page uses dev WEB4; no separate service, no new DNS).

## Progress

| Part | State |
|---|---|
| Sandbox service (HoloNET repo, branch `work/sandbox-web4`) | Written. 19/19 unit tests pass. Tests against a real conductor are running in CI; no result yet |
| WEB4 gateway and container (branch `work/holonet-sandbox`) | Written. Supervisor tests 5/5. Controller tests and image build not run yet |
| Page | Written. Not deployed, not checked in a browser yet |
| Live on dev WEB4 | Not started |
| Side-by-side prototype | Waiting for the session that owns it |

## Open

- Dev WEB4 needs `OASIS_SANDBOX_HOLONET=true` (not a secret), and `OASIS.Sandbox.Sidecars.OnDemand` must be on in its DNA (not confirmed).
- Several visitors in one HyperNET zone, and the prototype, stay off the public site until their owner clears them.

## 2026-12-07

- **What worked before:** the page answered 200, but its service address did not resolve, so nothing on it worked. Dev WEB4 was healthy and `POST /api/sandbox/session` worked.
- **A conductor does start on dev WEB4:** one HoloOASIS query returned 3 real rows. The first call took 195.7 s, the next two 1.6 s and 1.8 s.
- **Design:** the sandbox service runs as its own supervised process beside WEB4, with its own temporary conductor. WEB4 signs visitors in and passes fixed operations on.
- **Faults found in the old service and fixed:** a demo that timed out freed its place while still running; a failed clean-up forgot the visitor's keys; one hung conductor call blocked everyone; demo failures were shown as normal output.
- **Docs:** the entry that asked David to deploy a service and add DNS is corrected, with E3 and E5 (Development `7c6962fffc`, master `92a9bceee2`).
