# STARNET store end-to-end work log

Owner — Lumen (GPT). Opened 2026-12-14.

## Inventory

Baseline STARNET `origin/main` at `4a6a310f2e7217f8e130ed7275194561d480aa11`. The registry declares **21** catalogue types. The request refers to 24. Reconcile the three-type difference against the guides and WEB5 before finalizing the count. Shared catalogue controls below are provisional until each type capability is traced. Count one check per semicolon-delimited acceptance item. A check is done when a real isolated browser run proves it on both projects, with independent API readback and cleanup for writes. Menu, dialog and form sub-actions will be expanded into individual checks as their specs are enumerated.

**Browser acceptance: 0/464**

| Screen or area | Route or surface | Acceptance checks | Done/total |
|---|---|---|---:|
| Store | `/store` | Anonymous sign-in banner; published sections; search; group chips; catalogue tiles; See all; exact result card navigation | 0/7 |
| Navigation | `Navbar and sidebar` | Logo; mobile drawer open and close; every group and registered menu entry; active route; STAR menu; ignite; reconnect; demo setting; Beam In; signup; account menu; My Creations; OPORTAL avatar; settings; sign out; external OPORTAL developer link | 0/16 |
| My Creations | `/dashboard` | Anonymous gate; owned counts and list; type shortcuts; all Create menu entries; empty-state creation; exact item navigation | 0/6 |
| OAPP Builder | `/oapp-builder` | Anonymous gate; all component tabs; add and remove component; select component; edit name; add/edit/remove typed fields; add/remove connections; preview open and close; Save OAPP dialog and persisted record; Deploy OAPP from preview | 0/10 |
| Quest Builder | `/quest-builder and /quest-builder/:id` | Anonymous draft; sign-in gate on existing quest; load exact quest; objectives and events palettes; add and drag objectives; reorder; remove; attach and remove events; quest fields and rewards; prerequisites; game selection; save draft and reopen exact quest | 0/12 |
| NFT mint | `/nfts/mint` | Anonymous gate; NFT; GeoNFT; chain and standard; metadata storage; wallet destination; geolocation grant and refusal; spawn parameters; mint and independent chain/API readback | 0/9 |
| Competition | `/competition` | Leaderboard selector and results; own rank, score and league; anonymous board; empty results | 0/4 |
| STAR CLI | `/star-cli` | Every command tab; copy command including arguments; access flags and links | 0/3 |
| Plans | `/subscription/plans` | Read plans; select each eligible plan; sign-in gate; current plan state; Stripe test checkout; contact link | 0/6 |
| Checkout return | `/subscription/success` | Anonymous return after sign-in; missing session; check again; retry error; confirmed subscription; dashboard and back-to-plans links | 0/6 |
| Settings | `/settings` | Anonymous Beam In; signed-in identity; each service status | 0/3 |
| Messaging | `/messaging` | Anonymous gate; load inbox and conversation; compose and send; offline queue and real reconnect delivery; push enable and disable; service worker registration and receipt | 0/6 |
| Contact | `/contact` | Support destinations; linked resources and mail handoff | 0/2 |
| Sign-in | `/avatar/signin` | Username and email sign-in; password visibility; validation; rejected credential; successful protected return; signup link | 0/6 |
| Signup | `/avatar/signup` | Required fields; password confirmation and visibility; terms link and consent; submission and independent avatar readback; Beam In link | 0/5 |
| OPORTAL handoff | `/avatars` | Destination link and Back to Store | 0/1 |
| OPORTAL handoff | `/karma` | Destination link and Back to Store | 0/1 |
| OPORTAL handoff | `/wallets` | Destination link and Back to Store | 0/1 |
| OPORTAL handoff | `/my-data` | Destination link and Back to Store | 0/1 |
| OPORTAL handoff | `/hyperdrive` | Destination link and Back to Store | 0/1 |
| OPORTAL handoff | `/onet` | Destination link and Back to Store | 0/1 |
| OPORTAL handoff | `/ONET` | Destination link and Back to Store | 0/1 |
| OPORTAL handoff | `/onode` | Destination link and Back to Store | 0/1 |
| OPORTAL handoff | `/oasisdna` | Destination link and Back to Store | 0/1 |
| OPORTAL handoff | `/map` | Destination link and Back to Store | 0/1 |
| OPORTAL handoff | `/hypernet` | Destination link and Back to Store | 0/1 |
| OPORTAL handoff | `/keys` | Destination link and Back to Store | 0/1 |
| OPORTAL handoff | `/social` | Destination link and Back to Store | 0/1 |
| OPORTAL handoff | `/video` | Destination link and Back to Store | 0/1 |
| OPORTAL handoff | `/eggs` | Destination link and Back to Store | 0/1 |
| OPORTAL handoff | `/dev-portal` | Destination link and Back to Store | 0/1 |
| OPORTAL handoff | `/subscription/usage` | Destination link and Back to Store | 0/1 |
| OPORTAL handoff | `/subscription/manage` | Destination link and Back to Store | 0/1 |
| OPORTAL detail handoff | `/karma/:id` | Destination link and Back to Store | 0/1 |
| OPORTAL detail handoff | `/avatars/:id` | Destination link and Back to Store | 0/1 |
| OPORTAL detail handoff | `/my-data/:id` | Destination link and Back to Store | 0/1 |
| Redirect | `/` | Exact destination | 0/1 |
| Redirect | `/home` | Exact destination | 0/1 |
| Redirect | `/starnet-store` | Exact destination | 0/1 |
| Redirect | `/starnet-store/:id` | Exact destination | 0/1 |
| Redirect | `/store/:id` | Exact destination | 0/1 |
| Redirect | `/metadata` | Exact destination | 0/1 |
| Redirect | `/star-plugins` | Exact destination | 0/1 |
| Redirect | `/chat` | Exact destination | 0/1 |
| Redirect | `/messages` | Exact destination | 0/1 |
| Unknown route | `404` | 404 screen; Back to the Store | 0/2 |
| Cross-cutting | `Browser projects` | Desktop journey; mobile journey; anonymous boundaries; owner and non-owner boundaries; no console errors; no uncaught exceptions | 0/6 |
| Error and wait states | `Every applicable API-backed action` | API down and recovery; real 401; real 403; empty catalogue; slow service; immediate indicator; disabled trigger; real stage text; cold-start notice; elapsed time; timeout; readable error and Retry | 0/12 |
| OAPPs | `/oapps` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine; CLI command display and copy | 0/15 |
| Templates | `/templates` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine; CLI command display and copy | 0/15 |
| Quests | `/quests` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine; edit in Quest Builder; CLI command display and copy | 0/16 |
| Missions | `/missions` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine; CLI command display and copy | 0/15 |
| Chapters | `/chapters` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine; CLI command display and copy | 0/15 |
| Games | `/games` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit (Mine unavailable in registry); CLI command display and copy | 0/14 |
| NFTs | `/nfts` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine; CLI command display and copy | 0/15 |
| GeoNFTs | `/geonfts` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine; CLI command display and copy | 0/15 |
| Geo HotSpots | `/geo-hotspots` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine; CLI command display and copy | 0/15 |
| Inventory Items | `/inventory` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine; CLI command display and copy | 0/15 |
| Celestial Bodies | `/celestial-bodies` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine | 0/14 |
| Celestial Spaces | `/celestial-spaces` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine | 0/14 |
| Parks | `/parks` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine | 0/14 |
| Holons | `/holons` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine; CLI command display and copy | 0/15 |
| Zomes | `/zomes` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine; CLI command display and copy | 0/15 |
| Runtimes | `/runtimes` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine; Publish Runtime with custom and existing runtime; upload stages; CLI command display and copy | 0/17 |
| Libraries | `/libraries` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine; CLI command display and copy | 0/15 |
| Plugins | `/plugins` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine; CLI command display and copy | 0/15 |
| Celestial Body MetaData | `/metadata/celestial-bodies` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine | 0/14 |
| Holon MetaData | `/metadata/holons` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine; CLI command display and copy | 0/15 |
| Zome MetaData | `/metadata/zomes` | List and exact detail; search; active and deactivated filters; pagination; card navigation; create and edit; publish and unpublish; republish; deactivate and reactivate; clone; delete and exact-ID absence; download and package inspection; dependency add and edit; Mine; CLI command display and copy | 0/15 |

## Defects

| ID | Screen | Action | Symptom | Root cause | Fix | Test | State |
|---|---|---|---|---|---|---|---|
| STARNET-11-001 | OAPP Builder | Deploy OAPP from preview | The visible Deploy OAPP button has no action. | The preview renders the button without an event handler. The WEB5 OAPP guide documents a deploy route separately from publication, but the shipping controller and SDK have no matching deploy operation. | Reconcile the deployment contract before wiring the action. | Builder browser case covers preview and Save OAPP. Deployment acceptance remains open. | Source-confirmed, open |
| STARNET-11-002 | Quest Builder | Retry after a partially completed save | A successful draft creation followed by a failed update leaves a draft and retry can create a second one. | The new draft ID lived only in the failed save call. The retry took the fresh create path. | Retain the acknowledged ID before updating, prevent concurrent saves and reset the builder when its route ID changes. | Desktop and mobile cases abort one native update after real draft creation, use Retry and check the same exact ID and a single owned draft through STAR. | Fix pushed. Live regression pending. |
| STARNET-11-003 | Shared catalogue | Paginate results | Every matching result is rendered with no page controls. | The list query and grid hold the entire response, then filter and sort it in memory. | Pending pagination through the list contract. | Catalogue lifecycle cases exercise search and exact card navigation. Pagination acceptance remains open. | Source-confirmed, open |

## Evidence and cleanup

- 2026-12-14 — Source inventory started from App, navigation, the catalogue registry and page controls. Browser and real API audit pending. No test data or runtimes created.
- 2026-12-14 — Lumen (GPT) pushed the initial [STARNET Playwright suite](https://github.com/NextGenSoftwareUK/STARNET/commit/6f2f4c6980e885249c2253e99fe852c5f736a167). Playwright discovered 78 cases across desktop and mobile from the navigation, OPORTAL handoff and store specs. Missing API inputs cause configuration to fail. The discovery run did not launch a browser or connect to an API, so browser acceptance remains 0/463.
- 2026-12-14 — The existing OPORTAL CI startup runner provisions a marker-specific avatar database and separate outbox database names. Track 11 needs owned WEB4 and WEB5 on an approved dev DNA configuration before it can use that startup pattern. No shared Atlas traffic or site mutations were made.
- 2026-12-14 — Jest discovered zero tests at the `origin/main` baseline. Neither of the two messaging test paths in the task description was tracked at that revision. Check the messaging branch before merging any acceptance work into the store's shipping branch.
- 2026-12-14 — Both Jest test paths were confirmed on `origin/work/starnet-messaging-safety-push`. Removed the STARNET worktree's temporary npm install and test-discovery outputs.
- 2026-12-14 — Added the first owned browser CI job. It pins the STARNET commit and Chromium, verifies the accepted WEB4 image receipt, publishes matching shipping WEB5, keeps the configured dev database name on the disposable Mongo engine, and uploads Playwright JSON and failure traces. Subscription usage is disabled for this initial read-only browser run to avoid the older side-store configuration. Checkout and authenticated acceptance remain open. Local validation checked the runner and workflow syntax and verified the database setting without starting either API.
- 2026-12-14 — The [first workflow submission](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49466164112) failed before job creation. Moved the browser path from job scope to step scope. The [replacement run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49466304877) reached the job queue.
- 2026-12-14 — Added [real SDK round-trip smoke assertions](https://github.com/NextGenSoftwareUK/STARNET/commit/d6a62bb3a6040d5cccb46581c04ad719b4b532b1) for every registry type, including independent ID and mutation readbacks, ZIP download, and fixture deletion. CI now provisions a disposable avatar through the existing WEB4 dev registration and verification path and supplies credentials to the smoke child process. Three local negative inputs failed closed and produced dated JSON evidence. Removed those temporary reports. The smoke has yet to run against live isolated APIs.
- 2026-12-15 — Added [authenticated browser cases](https://github.com/NextGenSoftwareUK/STARNET/commit/69c3c8f457f496159b261ac5c73a69251ebc1957) for WEB4 sign-in and sign-out and for catalogue create, edit, Mine, search, publish, ZIP download, unpublish and deletion across every registered type. The CI starter creates separate disposable browser and smoke avatars using the WEB4 dev signup contract. Authenticated failures attach stage names and HTTP status events without retaining request bodies, form values or tokens. Anonymous failures still retain Playwright traces. Local TypeScript validation passed and Playwright discovered 122 cases. Live acceptance remains 0/463.
- 2026-12-15 — Confirmed all 21 registry entries resolve their declared methods in locked WEB5 SDK 1.0.6. The SDK's map entities, OAssets and portals modules expose game/map operations without a matching store catalogue route or the shared publication lifecycle. The three guides do not enumerate a 24-type store registry. Catalogue count remains 21 on this revision. The 24-type expectation remains open for reconciliation against any other shipping revision.
- 2026-12-15 — [Authenticated CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49467550363) is queued. Removed the local npm install after static validation and test discovery. No browser was launched locally and no fixture was created locally.
- 2026-12-15 — Added [desktop and mobile cases for OAPP Builder, Quest Builder, Competition, Settings, STAR CLI and Help](https://github.com/NextGenSoftwareUK/STARNET/commit/f7a5117b94b1c718598a1f299d5c1108c951d8a6). Builder tests independently read the saved layout and quest objectives from STAR by exact ID and delete their owned drafts. Settings and Competition check actual browser calls to owned APIs. Playwright discovered 134 cases and TypeScript passed. Corrected the Store status assertion to use the shipping STAR controller's direct response. Added the dead Deploy OAPP control to the inventory, bringing it to 464 checks. No live acceptance has been counted.
- 2026-12-15 — The [134-case CI run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49468499106) is queued. Removed the owned npm install after test discovery. No local browser profiles or fixture data were created.
- 2026-12-15 — [Fixed Quest Builder's retry identity](https://github.com/NextGenSoftwareUK/STARNET/commit/54694c1). The form displays its create and update stages, holds the acknowledged draft after a failed update, and exposes Retry. Added browser assertions for the interrupted save and exact-ID retry.
- 2026-12-15 — Brought the existing messaging SDK upgrade, push UI, worker and Jest coverage onto the audit branch. [Added browser cases](https://github.com/NextGenSoftwareUK/STARNET/commit/ef3e9966b36c6d8555d9e5b3aa2e0614caea38b3) for offline send, recipient UI delivery, independent WEB4 sync by sent message ID, the actual push-disabled response and worker activation. Two owned browser avatars have isolated profiles and are cleaned up with the full disposable engine. Live push delivery and enabled subscribe/unsubscribe remain open.
- 2026-12-15 — The original image source lacks messaging device-key and VAPID routes. Pinned the [published WEB4 image at dd13e05f](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49412162450), which contains those routes, and build WEB5 from the same source checkout. CI inspects the immutable full image before startup. Its STARNET profile keeps the existing dev database name and does not start the packaged model engine or the legacy billing side stores.
- 2026-12-15 — TypeScript passed and Playwright discovered 138 cases. The two existing Jest suites passed all eight tests using an explicit test glob for the Windows worktree path. The existing React testing dependency emitted an act deprecation warning. Local npm dependencies were removed. No live acceptance has been counted.
