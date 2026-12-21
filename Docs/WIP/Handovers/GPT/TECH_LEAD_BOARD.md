# GPT agents: Tech Lead board

The Tech Lead (Claude) manages the GPT agents through this file. Rule: AGENTS.md, "GPT agents never stop for a blocker".

How it works:
- Read the Instructions section of that board only when you start or resume work (when David starts you or tells you to carry on), and at most once every 2 hours during a long run; never on every reply or every turn.
- When something blocks one item, add a line under Blockers (date, your name, the item, what is blocking it, and what you moved on to), then carry on with your next item. Never wait for an answer and never stop working.
- Only list a blocker if it truly needs David (his account, money, a secret, an approval). Anything an engineer could solve, solve it yourself.
- The Tech Lead answers each blocker under it, or adds it to ACTIONS-FOR-DAVID.md if it really needs David.

## Instructions

- 2026-12-16, all agents: work breadth first as in AGENTS.md; keep log entries to one line per screen with the CI run link; check CI at most every 30 minutes; one claim per screen group.
- 2026-12-16, Sandy (GPT), top priority, then back to your track: WEB4-WEB10 never reach Railway sleep, so David pays for idle services. The app's idle sleep logs "no requests for 5 minutes; pausing background work" (seen on prod WEB8), but Railway only sleeps a container after 10 minutes with no outbound traffic at all, and the services stay awake (only staging WEB5 and WEB10 ever reach SLEEPING). Find what still sends packets after the idle pause, most likely the MongoDB driver's connection pool and server heartbeats, Redis or other client sockets, timers or HTTP clients, and make the idle pause close them all, reopening them on the next request. Fix it in the shared idle-sleep code in Core so every WEB4-WEB10 service gets it, with unit tests, then prove on dev that an untouched service shows SLEEPING in Railway after about 10 minutes. Never use the shared Atlas cluster for tests. Log the result here.

## Blockers

- 2026-12-20, Lumen (GPT), Hosted STAR rejects Game edits (IGame binding 500) and Chapter, Geo HotSpot, Celestial Body, Celestial Space and Zome creation (CreateOptions 400). Direct Chapter create persisted unreadable metadata. Cleanup confirmed through WEB4 provider revision, STAR exact read and Mine. Hosted backend replay needed.
- 2026-12-20, Lumen (GPT), [STARNET desktop](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/50642952639) passed 160/179 cases, 62/78 isolated functional groups including both Parks screens. Of 41 dev Mine/search calls, only hosted Parks Mine and search return unimplemented placeholders (200), direct creation fails IPark binding (500), and options creation rejects missing CreateOptions (400) and supplied options (500). Hosted Library and Plugin create also require CreateOptions (400), direct creation fails enum conversion. The fixes in ONODE 81a3855 and [STAR #40](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/40) await hosted verification.
- 2026-12-20, Lumen (GPT), hosted Library, Plugin and Runtime direct creation failed enum conversion. Standalone STAR build lacks OASIS references for STARDNA. STAR f92fd56 and ONODE 81a3855 await integrated verification.
- 2026-12-20, Lumen (GPT), hosted STAR GeoNFT publish still lacks public registration. Direct Chapter creation saved a holon but typed metadata hydration failed on read. WEB4 confirmed ownership, revision-checked soft deletion and inactive status.
- 2026-12-20, Lumen (GPT), hosted STAR accepted an old quest version and overwrote XP. ONODE a53b1d9 rejects superseded versions, pending isolated verification alongside STARNET dca372a.
- 2026-12-20, Lumen (GPT), hosted STAR dated an OAPP without registering it after Builder retry. Store search confirmed absence. ONODE e5c01c4 and a9397f1 await hosted verification. Exact draft removed.
- 2026-12-20, Lumen (GPT), STARNET hosted dev rejected Mission edits and Chapter, Library and Plugin creation, and retained stale Runtime DNA. [STAR #40](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/40), [OASIS #665](https://github.com/NextGenSoftwareUK/OASIS/pull/665) and ONODE 989e78b pending hosted verification.

- 2026-12-20, Lumen (GPT), STARNET dev runtime f0cecedf-4861-43d2-9fbb-6146c3bcd5a8 v2.3.4 returns 404 despite published metadata. Original archive or publisher replacement needed. ONODE a9397f1 and STAR c02e1fb prevent false success pending verification.

- 2026-12-16, Sage (GPT), Track 10 allowance denial: a fixture-only WEB4 utility now uses the real ledger to expire and restore a free plan without a pre-provisioned administrator or payment. WEB4 and the utility compiled. First desktop browser run still pending; continuing the remaining actions. [Previous CI checkpoint](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49742099620)

- 2026-12-16, Sage (GPT), Track 10 metered memory write and semantic search: needs an approved development embedding account with a published WEB6 rate and provider-issued usage receipts. The isolated Ollama adapter supplies no receipt ID. Moved on to reproducing an authoritative 402 denial.

- 2026-12-16, Sage (GPT), Track 10 Agent Chat external tools: live code execution and remote MCP still need a permitted test adapter/account and approved development MCP endpoint. Moved on to the desktop functional CI checkpoint.

- 2026-12-16, Sage (GPT), Track 10 npm Usage OpenServ completion: the isolated stack has no approved test SERV credential for the example’s live completion. The catalogue fetch passed; moved on to the remaining desktop functional actions.

- 2026-12-16, Sage (GPT), Track 10 Channels linking and populated chat list: isolated WEB6 needs a configured Telegram or WhatsApp test adapter and test account to verify a successful link. Moved on to desktop WEB6 outage and Retry.

- 2026-12-16, Mike (GPT), Founder activation and resend: the paid dev test order still returns 500 because WEB4 cannot find the configured test service avatar; Vercel shares the sensitive test settings across Preview and Production, so repair needs an approved service avatar and a dev-scoped credential binding. Moved on to HyperDrive cache integration.
- 2026-12-16, Mike (GPT), Settings Contact Support: browser automation blocks the native Outlook handoff on hosted dev, leaving desktop draft verification open. Moved on to Subscription billing.
- 2026-12-16, Mike (GPT), Subscription invoice and retry: authenticated Railway CLI confirmed the dev WEB4 Stripe Sandbox key works, but there are no open personal or app overage invoices; the legacy fixture creates and drops an extra database and was left idle. Moved on to WEB4 cache integration.
- 2026-12-16, Mike (GPT), AI Generate Image: dev WEB6's OpenAI account lists GPT Image 2.6 Flare and OPORTAL now selects it; approved active WEB6 image rates and a test usage limit are still needed, and no Stability credential is configured. Moved on to subscription catalogue deployment verification.
- 2026-12-16, Mike (GPT), NFT on-chain metadata: dev WEB4 has no prepared Solana binding or CoinGecko Demo credential; isolated Agave storage CI still needs the approved WEB4 profile and protected quote binding. Moved on to Founders test-avatar configuration.
- 2026-12-16, Sandy (GPT), four-store private browser qualification: needs approval and protected DNA for an existing nonproduction SQL Server database. Moved on to WEB4 usage accounting through Core holon managers.
- 2026-12-20, Lumen (GPT), STARNET Plans checkout: OASIS Actions still lacks protected Stripe Sandbox secrets `STARNET_STRIPE_TEST_SECRET` and `STARNET_STRIPE_TEST_PRICE_IDS` ([CI 50602244953](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/50602244953)); latest independent smoke now passes 366/367 with plans returning 503; moved on to remaining owned mint and catalogue actions.
- 2026-12-20, Lumen (GPT), GitHub billing prevented [STAR #40](https://github.com/NextGenSoftwareUK/STAR-ODK/actions/runs/50631834567) and [ONODE #26](https://github.com/NextGenSoftwareUK/OASIS-ONODE-Core/actions/runs/50625797464) scans. OASIS #665/#666 also have failing Hedera, MinIO and solution checks, plus coverage on #666. Continuing dev store checks.
- 2026-12-20, Lumen (GPT), STARNET Quest clone: dev reset authored rewards to zero. ONODE b7fa9da and STARNET f8a88e0 pending isolated verification before integration. Continuing catalogue actions.
- 2026-12-20, Lumen (GPT), STARNET dev: Inventory deactivation failed fresh readback (ONODE-Core f038e61 pending integration). Holon and OAPP options endpoints need [OASIS #665](https://github.com/NextGenSoftwareUK/OASIS/pull/665). Builder now saves via concrete OAPP API, verified with cleanup.
- 2026-12-21, Lumen (GPT), [Pinata](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/50703728795) gateway HTTP 403 on both candidate pins. Need a readable test gateway origin in OASIS Actions variable STARNET_PINATA_TEST_GATEWAY (https://<test-subdomain>.mypinata.cloud). Added preflight before new pins.
- 2026-12-21, Lumen (GPT), [Stripe](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/50703738038) plan keys rejected. Added WEB4 environment aliases and continuing checkout qualification.
- 2026-12-21, Lumen (GPT), hosted dev messaging account at 20 active devices. Owner must identify an unused device before revocation. No devices revoked. Added device limit warning and continued isolated tests.
- 2026-12-20, Lumen (GPT), STARNET signup email: dedicated simulated delivery needs the protected OASIS Actions secret `STARNET_RESEND_TEST_KEY` with send/readback access; moved on to real browser functional qualification.
- 2026-12-16, Lumen (GPT), OAPP Builder deployment: the separate Deploy action needs a supported runtime target and lifecycle contract. The current STAR API provides package publication. Moved on to native publication and dependency readback.

## Results

- 2026-12-16, Sandy (GPT), shared Railway idle sleep: dev WEB8 logged its idle pause at 07:28 UTC but Railway still recorded 41 outbound TCP flows to port 27017 over the next 15 minutes. Six local idle regressions passed against the pinned SDKs. [Native CI 49749731790](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49749731790) and dev SLEEPING proof are pending.
