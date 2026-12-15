# WEB6 sandbox end-to-end work log

Owner Sage (GPT). Earlier Track 10 entries by this session used Nova (GPT). Initial inventory recorded 14 December 2026. Overall progress **0/11 screens** and **0/79 inventory checks**.

Scope is the canonical Web6Site sandbox against dev WEB6 and dev WEB4. An item earns completion after its applicable browser journey passes in Chromium, Firefox and WebKit at desktop 1440×900, iPad tablet and Pixel 7 phone sizes in CI. For writes, the test must independently read back the result and clean up run-created data. The two outbound links require destination verification without running tests against production APIs.

### Browser matrix and artifacts

Effective 15 December 2026, screen acceptance is **0/11 screens**. Track 10 requires nine size and engine combinations for the header and ten tabs. A screen earns acceptance after the real journeys, layout and accessibility checks, and approved screenshot comparisons pass in CI.

The approved review gallery lives in Web6Site at `tests/e2e/gallery/index.html`. Each screen has a grid linking to its nine approved images in `tests/e2e/__screenshots__`. The gallery points to those same files so it does not duplicate them. CI compares committed baselines and does not create missing snapshots. Only a failed browser run retains diagnostic artifacts, for 30 days. Missing baselines fail and contribute candidate PNGs to that run’s diagnostics; CI never adds them to the repository. No WEB6 gallery has been approved yet. Web6Site `8cc03ef` puts all nine browser projects in one CI job and generates a single pre-approval review page inside the failure diagnostics. The HTML uses each diagnostic PNG in place. Locally, the generator linked 33 distinct real captures across 11 screens at three Chromium sizes. [Consolidated browser run](https://github.com/NextGenSoftwareUK/Web6Site/actions/runs/49483586513) passed 243 checks. All nine failures were missing approved baselines. Its [single diagnostic review archive](https://github.com/NextGenSoftwareUK/Web6Site/actions/runs/49483586513/artifacts/16853580724) contains the review page and all 99 candidates. It represents Web6Site `8cc03ef`. The [refreshed browser run](https://github.com/NextGenSoftwareUK/Web6Site/actions/runs/49484820531) likewise passed 243 checks and captured all 99 images in [one review archive](https://github.com/NextGenSoftwareUK/Web6Site/actions/runs/49484820531/artifacts/16853616936) for Web6Site `44390c8`. [Browser CI for the schedule session and Retry fix](https://github.com/NextGenSoftwareUK/Web6Site/actions/runs/49485465724) is running on `5fa732e`.

After an approved run, update the baseline PNGs and run `node tests/e2e/review-gallery.cjs` in Web6Site to regenerate the single gallery. Commit the approved PNGs and the gallery together. CI checks the committed gallery against the same data, and its summary links the version it checked. The OASIS gallery index and this log record the approved gallery and date.

Test account and provider test-mode requirements apply to payment, email and wallet surfaces. The public and anonymous browser run never submits registration or sends messages.

Browser CI [49476099452](https://github.com/NextGenSoftwareUK/Web6Site/actions/runs/49476099452) completed on all three engines. In each engine the three screenshot gates failed because approved baselines were missing, and the phone comparison check tried to verify an element before scrolling to it. Web6Site `dea0680` scrolls the WEB6 header into view, then verifies both horizontal bounds and the absence of sideways scrolling. Final browser acceptance is still pending.

The scoped BRAID inspection fix is on OASIS Development at `8d3a6bf99e`, with the WEB6 submodule and Railway manifest both pointing to `18aabe6892`. Isolated native CI [49470685000](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49470685000) passed before integration. Development qualification [49477321768](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49477321768) passed. Exact graph-application evidence is still outstanding. The API and sandbox work is claimed at `bc4f31f3b1`; the current sandbox solve disables semantic caching with `CacheTtlSeconds: 0`, which bypasses both lookup and persistence. The existing REST, gRPC, GraphQL and MCP entry points do not yet all pass through the same BRAID enrichment path. WEB6 candidate `1ad71fc` inserts a matching BRAID diagram in full or reports degraded enrichment. A graph rejected by the context budget or task match does not increment persisted reuse. Three context tests and the native LocalFile graph-reuse regression passed locally. WEB6 candidate `964818e` pins the fetched graph ID and version, rejects a mismatch before provider dispatch, and returns the applied graph after a successful completion. The prototype is mirrored in REST, SSE, the gRPC and GraphQL completion contracts, MCP, the generated SDK types, Postman, and both documentation sites. Web6Site `2528176` only reports success when the response confirms the selected graph. All three anonymous Chromium BRAID checks and the page syntax gate passed. [Browser CI](https://github.com/NextGenSoftwareUK/Web6Site/actions/runs/49482339123) completed with 243 passing checks and nine failures for missing approved visual baselines. SDK `7158d4a` passed strict TypeScript declaration checking. The static WEB6 surface counts were SDK 125/125, MCP 123/123, Postman 125/125, gRPC 111/111 and GraphQL 111/111. Repository-wide verification still reported missing WEB4 MCP routes and absent checkouts for other surfaces. The complete backend build and all six focused BRAID tests passed locally. [Exact-pin BRAID CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49482593100) passed. WEB6 `42f0221` validates and applies a pinned graph before running FAHRN or any other enrichment. The local suite passed all seven regressions. [CI on the updated exact pin](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49484010831) passed. The local checks included real REST and SSE handler conflicts with FAHRN enabled. The BRAID-only Development composition at OASIS `7f20ff59cf` and WEB6 `eaddf350d` keeps the existing Core pin and the deployed schedule store. [Scoped qualification](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49485639426) is running. The authenticated browser solve remains unverified. Railway’s dev inventory shows WEB4 and WEB6 on the standard Development services and no separately identified Track 10 fixture. The prior private Ask runner still creates a separate outbox database and does not establish isolated hosted routing.

Web6Site `dea0680` passed 12 focused Playwright checks in local Chromium across all three sizes. Browser CI [49477046218](https://github.com/NextGenSoftwareUK/Web6Site/actions/runs/49477046218) completed with 81 passing checks per engine. Its nine failed checks were the missing approved screenshot gates, one per project. The phone comparison checks passed in Chromium, Firefox and WebKit.

### Schedule creation and storage

Web6Site `b22dfec` validates schedule inputs before submission and checks WEB6’s creation receipt before reporting success. When WEB6 returns an incomplete receipt, the page asks the user to check My schedules before submitting again. Schedule refresh continues to report its own result. The syntax gate and six focused Playwright checks passed in local Chromium at desktop, tablet and phone sizes. Those runs covered validation and anonymous read retry. Authenticated creation, readback and cleanup remain open.

The active WEB6 registration constructs `MongoAgentScheduleStore` from ledger configuration; schedules and runs use direct collections. Native schedule storage, including worker lease and audit semantics, is claimed on the OASIS claims branch at `53707309ff`. The direct store was inspected without connecting to its database. Core task commit `62c0468` adds a protected conditional batch write that requires an explicit create or revision precondition for every system record. The net10.0 Core build passed against the pinned source dependencies. WEB6 candidate `5b142b9` and Core candidate `c3e13d5` are paired on the Track 10 task branch for CI. The candidate WEB6 store now maps schedules and their audit records through HolonManager, revision-checks lease acquisition and commits audit plus schedule advancement together. The full WEB6 WebAPI build passed. A focused in-memory native SQLite test passed expired lease replacement, stale-run refusal, audit readback and schedule deletion. The expanded local run passed with two independently configured managers competing for one due lease. One claim won. [Native schedule CI on the first paired pins](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49479022454) passed. The current runtime registration is unchanged pending native regression evidence and a compatible migration for legacy records. WEB6 `b2ab666` uses a provider-side CQL limit of 32 candidates for due leases and applies the requested history limit at the provider. It re-reads each claim candidate at the write authority before committing. The native SQLite regression passed with future and paused records present, strict expiry at the lease boundary, and ordered history with an explicit limit. [Task-branch CI for the bounded queries](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49480178457) passed with the updated Core protection keys and WEB6 queries.

[Schedule CI on the paired BRAID and schedule pins](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49484010865) passed. The cutover must fence the legacy worker, preserve existing schedule IDs and deleted-schedule audit history, and verify the native destination before enabling the replacement worker. No legacy collection or shared Atlas connection was used to build or test the candidate.

### Screen acceptance checklist

Each row requires all action journeys, applicable wait checks, automated layout and axe checks and a matching approved screenshot across the nine CI projects. The central [UI gallery index](../Testing/UI_GALLERIES.md) records the latest approved run.

| Screen | Done/total | Remaining acceptance |
| --- | --- | --- |
| Header and sign-in | 0/1 | Isolated authentication, all-engine layout and approved screenshots |
| Agent Chat | 0/1 | Streaming, agent tools and feedback against isolated Development, all-engine layout and approved screenshots |
| Channels | 0/1 | Grant lifecycle, link-code verification and linked-chat reads, all-engine layout and approved screenshots |
| Schedules | 0/1 | Grant lifecycle, scheduling, run history and cleanup, all-engine layout and approved screenshots |
| vs Router and Hermes | 0/1 | All-engine layout, link verification and approved screenshots |
| Platform | 0/1 | Authenticated readiness and usage, all-engine layout and approved screenshots |
| BRAID | 0/1 | Exact graph application proof, all-engine layout and approved screenshots |
| FAHRN + OpenServ | 0/1 | Live catalogue, registry, estimates and dispatch, all-engine layout and approved screenshots |
| Memory Hierarchy | 0/1 | Live memory readback, search, permitted propagation and cleanup, all-engine layout and approved screenshots |
| Cost Comparison | 0/1 | All-engine calculator and layout coverage and approved screenshots |
| npm Usage | 0/1 | Run the displayed examples against isolated Development, all-engine layout and approved screenshots |

## Inventory

| Screen | Check | Done/total | Evidence |
| --- | --- | --- | --- |
| Header | Sign in and obtain WEB4 session | 0/1 | Pending |
| Header | Wait bar, elapsed time and Retry | 0/1 | Pending |
| Header | Paste an existing WEB4 JWT and load authenticated chat choices | 0/1 | Pending |
| Agent Chat | Open and load model and agent selectors | 0/1 | Pending |
| Agent Chat | Stream Send | 0/1 | Live stream pending |
| Agent Chat | Select streamed chat or run the tool-enabled agent | 0/1 | Local mode and controls pass. Live agent run pending |
| Agent Chat | New conversation | 0/1 | Pending |
| Agent Chat | Thumbs up | 0/1 | Pending |
| Agent Chat | Thumbs down | 0/1 | Pending |
| Agent Chat | Memory toggle | 0/1 | Pending |
| Agent Chat | Code sandbox toggle | 0/1 | Pending |
| Agent Chat | Model and agent selection | 0/1 | Pending |
| Agent Chat | Remote MCP input | 0/1 | Pending |
| Agent Chat | Task category input | 0/1 | Pending |
| Agent Chat | Enter sends and Shift+Enter inserts a line break | 0/1 | Pending |
| Channels | Open tab | 0/1 | Pending |
| Channels | Create grant | 0/1 | Pending authenticated readback |
| Channels | Enter a channel monthly budget | 0/1 | Passed local validation |
| Channels | Generate link code | 0/1 | Pending |
| Channels | My linked chats | 0/1 | Pending |
| Channels | Channel selection | 0/1 | Pending |
| Schedules | Open tab | 0/1 | Pending |
| Schedules | Create schedule grant | 0/1 | Pending authenticated readback |
| Schedules | Enter a separate schedule monthly budget | 0/1 | Passed local validation |
| Schedules | Create schedule | 0/1 | Pending |
| Schedules | My schedules | 0/1 | Pending |
| Schedules | Display recent execution results for each listed schedule | 0/1 | Pending |
| vs Router and Hermes | Open tab and verify comparison claims | 0/1 | Pending |
| vs Router and Hermes | OpenRouter server tools source link | 0/1 | Pending CI |
| vs Router and Hermes | OpenRouter workspaces source link | 0/1 | Pending CI |
| vs Router and Hermes | OpenRouter retrieval source link | 0/1 | Pending CI |
| vs Router and Hermes | Hermes Agent source link | 0/1 | Pending CI |
| vs Router and Hermes | Hermes scheduler source link | 0/1 | Pending CI |
| Platform | Open tab | 0/1 | Pending CI |
| Platform | Run unauthenticated public health check | 0/1 | Passed on three local Edge sizes against dev WEB6 |
| Platform | Show spinner, real stage text and a disabled action during the public health request | 0/1 | Passed on three local Edge sizes against dev WEB6 |
| Platform | Run Readiness Check and verify all five endpoint results | 0/1 | Pending |
| Platform | Display signed-in usage from GET /v1/usage | 0/1 | Pending |
| BRAID | Open tab | 0/1 | Pending |
| BRAID | Fetch Graph | 0/1 | Pending |
| BRAID | Solve with BRAID | 0/1 | Pending |
| BRAID | Task type selection | 0/1 | Pending |
| FAHRN + OpenServ | Open tab | 0/1 | Pending |
| FAHRN + OpenServ | Load OpenServ Catalog | 0/1 | Pending |
| FAHRN + OpenServ | List Agents | 0/1 | Pending |
| FAHRN + OpenServ | Estimate Cost | 0/1 | Pending |
| FAHRN + OpenServ | Solve Now | 0/1 | Pending |
| FAHRN + OpenServ | Mode and task type selection | 0/1 | Pending |
| Memory Hierarchy | Open tab | 0/1 | Pending |
| Memory Hierarchy | Load Earth Holon | 0/1 | Pending |
| Memory Hierarchy | Create User Holon | 0/1 | Pending |
| Memory Hierarchy | Write Memory | 0/1 | Pending |
| Memory Hierarchy | Semantic Search | 0/1 | Pending live authenticated search |
| Memory Hierarchy | Enter a separate search query | 0/1 | Local validation passed |
| Memory Hierarchy | Propagate Up | 0/1 | Pending |
| Memory Hierarchy | Retention selection | 0/1 | Pending |
| Cost Comparison | Open tab | 0/1 | Pending |
| Cost Comparison | Calculate | 0/1 | Pending |
| npm Usage | Open tab | 0/1 | Pending |
| npm Usage | Install published package | 0/1 | Pending |
| npm Usage | Run SDK setup example | 0/1 | Pending |
| npm Usage | Run FAHRN example | 0/1 | Pending |
| npm Usage | Run OpenServ fetch example | 0/1 | Pending |
| npm Usage | Run streaming fetch example | 0/1 | Pending |
| Cross-cutting | WEB6 home link | 0/1 | Pending |
| Cross-cutting | Create one free link | 0/1 | Pending |
| Cross-cutting | Anonymous state | 0/1 | Pending |
| Cross-cutting | Signed-in state | 0/1 | Pending |
| Cross-cutting | Mobile layout and navigation | 0/1 | Pending nine-combination CI |
| Cross-cutting | Review screenshots for header and ten tabs at desktop size | 0/1 | Local Edge 11/11. Three-engine CI pending |
| Cross-cutting | Review screenshots for header and ten tabs at iPad size | 0/1 | Local Edge 11/11. Three-engine CI pending |
| Cross-cutting | Review screenshots for header and ten tabs at Pixel 7 size | 0/1 | Local Edge 11/11. Three-engine CI pending |
| Cross-cutting | API unavailable | 0/1 | Pending |
| Cross-cutting | 401 | 0/1 | Pending |
| Cross-cutting | Allowance unavailable / 402 | 0/1 | Pending |
| Cross-cutting | 429 | 0/1 | Pending |
| Cross-cutting | Timeout | 0/1 | Pending |
| Cross-cutting | Parse both page scripts | 0/1 | Pending |
| Cross-cutting | Load the explicit favicon without a console error | 0/1 | Pending CI |

## Defects

| ID | Screen | Action | Symptom | Root cause | Fix | Test | State |
| --- | --- | --- | --- | --- | --- | --- | --- |
| T10-001 | All | Page startup | A syntax error stopped script execution before Web6Site commit 87b249e | An apostrophe terminated a single-quoted billing error message | Web6Site d550651 adds a syntax gate for classic and module scripts | Current source and 87b249e pass locally. The parent of 87b249e fails at the unescaped apostrophe | Syntax CI run 49464968528 queued |
| T10-002 | Agent Chat | Send | The requested token stream is absent from the interactive action | At Web6Site 98325a3, `agentSend` awaits JSON from `POST /v1/agent/run`. The `/v1/complete/stream` route appears in the npm example | Web6Site 7c2d226 adds explicit streaming and tool-enabled agent modes using the existing APIs | Desktop and mobile passed mode, keyboard, anonymous error and conversation reset checks. Still need real output before completion and agent readback | Local suite passed 16/16. Live transport pending |
| T10-003 | Schedules | My schedules | Failed run lookups can make a schedule appear to have no runs | The per-schedule runs request silently catches errors | Web6Site fdb151e keeps the creation receipt, shows per-schedule errors and routes Retry to the history read | Anonymous read Retry passed on desktop and mobile. Real list and per-schedule endpoint failure coverage is pending isolated fixture | Local suite passed 12/12. Live test pending |
| T10-004 | All | Page startup | The browser requested a missing favicon and generated a 404 | The sandbox did not declare an icon and the site had no default favicon | Web6Site d3694f2 declares and ships the WEB6 sandbox icon | Navigation checks require the declared icon to return a successful response and fail on any console error | Passed on desktop and mobile locally. Browser CI queued |
| T10-005 | npm Usage | Run examples in Node | FAHRN and OpenServ rely on a client from another snippet, streaming relies on an undeclared JWT, and examples omit response checks | Browser documentation embeds fragments with neither shared setup instructions nor self-contained setup | Web6Site 698060c provides standalone modules using the published 2.2.0 SDK and real error checks | Both browser projects read the visible examples and launch the exact text with Node, verifying imports and the missing-token error | Passed locally without a token. DEV API execution remains pending |
| T10-006 | vs Router and Hermes | Read comparison on desktop and mobile | Several product capability claims were obsolete. The small-screen table had no independently scrollable region | The static matrix lacked official source links and assumed dated competitor capabilities | Use current official sources and a keyboard-focusable scroll region. Align the WEB6 comparison and partner guides | Browser checks assert rendered product capabilities, source hrefs and access to the WEB6 column on mobile | Public source destinations returned HTTP 200. Local desktop and mobile passed |
| T10-007 | Header | Create one free | The account creation link opened the generic OPORTAL landing page | The link used the site root instead of the signup route already used by OPORTAL | Link directly to /signup | Verify the href on desktop and mobile. The public signup route returned HTTP 200 | Local desktop and mobile passed. No registration submitted |
| T10-008 | Memory Hierarchy | Create User Holon | Creating before loading Earth could produce a User holon with no parent | The browser omitted the parent parameter unless Earth was already cached | 6b5ddaf resolves Earth first and validates both returned IDs | Anonymous preconditions passed in desktop and mobile. Parent readback requires isolated WEB6 | Pending live readback |
| T10-009 | Memory Hierarchy | Write Memory and Semantic Search | Semantic Search used the general search route, and writes did not include embeddings | Client wrote plain text and sent the memory editor text to the general query route | 6b5ddaf embeds through the real WEB6 embedding API, checks write acknowledgement and searches through the semantic endpoint with an independent query | Browser validates separate input and checks no unauthenticated requests. Exact semantic match and vector receipt remain pending live | Pending live readback |
| T10-010 | Memory Hierarchy | Propagate Up | Invalid holon IDs or absent receipts could appear as a zero-result success | The browser used unvalidated path input and defaulted a missing propagation count to zero | 6b5ddaf validates UUIDs and distinguishes a valid zero from a missing receipt without changing membrane rules | Invalid ID browser checks passed. Positive propagation needs a permitted synthetic memory in isolated storage | Pending live readback |
| T10-011 | Platform | Run Readiness Check | HTTP success alone could count as ready without required data, and public health did not display the version card | The page only checked rejected promises and hid public metrics | 327d111 validates the deployed contract and displays public or signed-in results with per-endpoint errors and the WEB4 usage plan | Public health passed in both local browser projects against dev WEB6. Authenticated readiness awaits isolation | Pending CI and authenticated verification |
| T10-012 | FAHRN + OpenServ | Load catalogue, estimate and solve | Invalid response data could look like an empty catalogue or zero-priced estimate; Solve depended on a browser preflight that assumed OpenServ was mandatory | The page discarded native dispatch admission and trusted absent response fields | bee7850 validates native data, displays the estimate caveat, removes the preflight and reports empty responses as errors | Desktop and mobile FAHRN precondition and npm checks passed locally. Authenticated catalogue, estimate and solve need isolated WEB6 | Live test pending |
| T10-013 | BRAID | Fetch Graph and Solve with BRAID | The panel displayed a response-cache hit after a graph lookup and reported the completion model as both generator and solver | Graph and completion data shared the same metrics, and task changes retained stale results | 27345f4 separates graph metadata and completion receipts, clears results on input changes and uses the existing WEB6 completion route with BRAID enabled | Anonymous/authentication checks and task reset passed locally on both browser profiles. Real graph and solve still pending | Partial client fix |
| T10-014 | BRAID | Independently verify graph lookup and solve | GET graph writes the reuse counter, and a successful completion does not prove that it applied a graph | The original inspection and solver lookups shared a reuse write. The completion response still has no positive graph-application receipt and permits degraded enrichment | OASIS-WEB6 18aabe6 separated read-only inspection from solver lookup across REST, gRPC, GraphQL and MCP. Web6Site 2528176 checks the returned graph ID and version. WEB6 964818e sends the receipt after provider success | A LocalFileOASIS test checks the persisted count before and after both paths. Live browser qualification must prove the exact graph was applied | The read-only inspection fix passed Development CI. Exact-pin completion CI passed. The authenticated dev browser receipt still needs verification |
| T10-015 | Browser CI | Install pinned Chromium | The first browser job failed before running the specs | ubuntu-latest resolved to Ubuntu 26.04, which pinned Playwright 1.58.2 did not support for Chromium in the recorded run | Web6Site cfddc64 pins Ubuntu 24.04 and uploads test artifacts when the test step runs | Browser install failure confirmed by run 49465870261. Syntax passed in the same job | Replacement browser CI queued |
| T10-016 | Channels and Schedules | Create grants | Schedule grants used a hidden value from the Channels tab, and pasted bearer prefixes could be added twice | Both buttons read one budget input and manually rebuilt Authorization | Web6Site e1f33c5 uses dedicated budgets with validation, normalizes bearer handling and requires a WEB4 receipt | Desktop and mobile validate independently before a request. Live grant scopes, budgets and revocation remain pending | Local pass |
| T10-017 | Channels | Generate link code and My linked chats | Failed or stale code responses could leave a prior code visible. A missing list could display as no linked chats | The browser lacked receipt validation and did not invalidate outputs on session or channel changes | Web6Site e1f33c5 validates channel and expiration, clears stale codes and expects an actual array for linked chats | Desktop and mobile passed anonymous preconditions. Live code readback and authorized linking remain pending | Local pass |
| T10-018 | Header | Sign in | Sign-in validation removed the signup link and usage explanation | The sign-in handler replaced the entire account note with status text | 2f48f05 renders sign-in feedback in a separate live region | Header tests passed at all three sizes in local Edge | CI pending |
| T10-019 | All tabs | Tablet navigation | The npm Usage tab was outside the hit-testable tab strip on iPad size | Horizontal scrolling was enabled only at widths of 620px or less | 2f48f05 allows the tab strip to scroll at every width | Every tab opened and all 33 screenshots were captured at the three local Edge sizes | CI pending |
| T10-020 | Header and ten tabs | Visual acceptance | Navigation could overflow, some text and controls were undersized, and controls lacked labels | Spacing, text sizes and labels were defined ad hoc in the page | Web6Site 45889db uses shared spacing tokens, accessible labels, wrap-safe controls and layout gates | 33/33 local Edge layout and axe checks passed. The candidate capture produced 33 PNGs locally in failure diagnostics. Approved nine-project CI and real isolated journeys remain pending | Local pass, pending full acceptance |
| T10-021 | Agent Chat | Enter, Shift+Enter and Retry | Firefox placed typed text before the newline after the second End key. Retry also re-read the current draft instead of using the original turn | The keyboard assertion assumed engine-specific caret navigation, and the shared Retry closure called a handler that re-read mutable DOM controls | bab98b6 verifies the newline first and binds Retry to the original draft, settings, account, conversation and idempotency key | 9/9 local Edge checks across the three sizes. Firefox CI and authenticated replay pending | Local pass |
| T10-022 | Shared wait controls | Block repeated action and report progress | Most actions showed aria-busy and rejected second calls in JavaScript, but the buttons still appeared actionable | Wait handling did not use the browser’s disabled state consistently | 685dfda makes the shared helper own native disabled and aria-busy state while preserving the prior progress and Retry UI | Header, chat and actual dev health passed 15/15 locally across three sizes. The enhanced desktop health test independently confirmed one request, elapsed time and the button re-enabled | CI pending |
| T10-023 | Schedules | Create schedule | Invalid input could reach WEB6 and a partial response could be presented as a saved schedule | The page did not validate the form or the creation receipt | Web6Site b22dfec validates both and preserves separate refresh feedback | Anonymous invalid-input journeys passed at all nine size and engine combinations in browser CI 49477046218 | Authenticated creation and readback pending |
| T10-024 | Schedules | Persist schedules and run audit | The active store uses direct collections and can write audit before discovering a lost lease | The schedule and audit mutations bypass the shared HolonManager transaction | Candidate store uses protected holons and one revision-checked write for audit plus schedule advancement | WEB6 WebAPI build succeeded; native SQLite fixture passed expired-lease, stale-run and audit-retention checks | Bounded-query CI and legacy cutover pending |
| T10-025 | Comparison | Verify the WEB6 column on phone | The browser check failed while the column was below the fold | The assertion made the initial vertical scroll position part of a horizontal layout rule | Web6Site dea0680 scrolls to the column before checking its whole width and page overflow | Phone projects passed on all three engines in browser CI 49477046218 | Screenshot and full screen acceptance pending |
| T10-026 | Shared wait panel | Wait for readiness or retry after an error | The transient panel had no layout assertions and its inline message could crowd the other controls | The progress, status and Retry controls shared one unmeasured inline layout | Web6Site 44390c8 wraps the panel with shared tokens and checks clipping, gaps, touch target, padding and axe while visible | Six focused Chromium checks passed across desktop, tablet and phone, using the real public health request and the anonymous graph retry | Cross-engine CI and authenticated wait paths pending |
| T10-027 | npm Usage | Run the BRAID completion example | The sample enabled BRAID without verifying the same graph was applied | The example preceded the pinned graph receipt | Web6Site 44390c8 uses the published SDK to fetch a graph and checks the returned ID, version and task type | 36 Chromium checks passed across the three sizes, including layout, axe, installed SDK methods and the displayed examples without credentials | Live authenticated examples pending |
| T10-028 | Schedules | Switch avatars during or after schedule activity | Old schedule rows, grants and errors could persist after a token edit, and an earlier response could repaint them | The schedule panel did not observe account changes or tag its requests with the account session | Web6Site 5fa732e clears account-bound state and discards responses from a previous session | Local Chromium passed the account-change regression and related controls at all three sizes. The test made no authenticated API calls | All-engine CI and live account-switch readback pending |
| T10-029 | BRAID | Retry Fetch Graph after an error | Retrying the read-only graph fetch still prompted for possible duplicate charges. The earlier assertion could pass after Playwright dismissed the prompt without a retry | The button retained its old write classification and the test only checked the final error | Web6Site 5fa732e uses direct Retry for the read and observes the new fetch stage in the test | Local Chromium passed across desktop, tablet and phone | All-engine CI and authenticated readback pending |

## Coordination and evidence

- Nova (GPT) claimed the roadmap and inventory on the claims branch. Sandy (GPT) owns wait feedback and control eligibility. Mike (GPT) owns Atlas namespace and catalogue publication. The claims ledger records the integration request.
- Canonical Web6Site main already contains Sandy (GPT)'s wait feedback and control eligibility changes at 6f16d83 and 98325a3. The Track 10 checkout starts at 98325a3. The shared site's dirty checkout was left untouched.
- Web6Site 3ea5dfb adds pinned desktop/mobile Playwright coverage for anonymous tab navigation and calculator arithmetic. Browser CI run 49465225899 was queued at first observation. These initial browser specs exercise client behavior without API actions.
- With d3694f2, local Edge passed 4/4 browser tests across desktop and mobile emulation. The pinned Chromium download timed out locally. The Chromium browser run for d3694f2 49465870261 and syntax run 49465870299 were queued at first observation. Inventory completion remains pending CI.
- Hosted testing is pending approved isolated routing for the Development WEB4 and WEB6 origins. The owner ledger records the required confirmation under WEB6-SANDBOX-TRACK10-DEV-ISOLATION. The existing Ask fixture sets a separate outbox database, and Track 10 will use a configuration that follows the current database policy.
- Web6Site 65ec256 had 10/10 local browser tests pass. The syntax gate also passed locally. Browser CI 49466951537 and syntax CI 49466951388 were queued at first observation.
- Public dev qualification used one credential-free GET /v1/health per browser project. The pinned health controller returns service version, status and timestamp without database operations. Its route bypasses API-key checks and the credential-free request bypasses JWT validation. No other dev request or hosted write was made.
- Web6Site 6b5ddaf passed 18/18 local browser tests across desktop and mobile Edge, and both scripts passed the syntax gate. No hosted calls were made. The previous pinned Chromium run 49467530690 had its browser job still queued without an assigned runner.
- Web6Site 27345f4 passed 22/22 local browser checks across desktop and mobile Edge. The public health check already passed separately and was excluded from this repeat. Authenticated BRAID was held because its existing GET writes to storage.
- Standalone syntax CI completed successfully in runs 49464968528 and 49465870299. This proves the static gate on those revisions. Track 10 still requires passing browser qualification on the current site code.
- The BRAID inspection contract is documented on the OASIS work branch in the REST reference and Postman collection, on OASIS-WEB6 18aabe6 in transport and MCP descriptions, in the WEB6 JavaScript SDK at 531554f, OASISDocsWebsite at 0d938c1 and OASISLearnWebsite at 75398bc. These candidate branches are scoped to Track 10 and have not been released. No API route, argument or response field changed. The OASIS work branch pairs the candidate gitlink and Railway manifest, and its native CI workflow requires an executed passing regression.
- The existing WEB4 sandbox qualification workflow contains an owned CI runner for WEB4 plus a pinned WEB6 Ask image and Ollama. That fixture is evidence of an isolation pattern. Hosted dev isolation and the WEB6 endpoint breadth required by Track 10 still need verification.
- The Development deployment pin for WEB6 was a0d19cd34f132db863a429dde193eb75060a4be2 when inspected. Schedules provide independent GET and DELETE by ID. Channels provide DELETE for bindings. The WEB6 controllers expose no DELETE for unredeemed link codes or memory holons. Those fixtures need a verified lifecycle through the existing managers, or destruction with the entire approved disposable environment. Don't infer resource cleanup from deleting the avatar alone.
- Web6Site 698060c passed 6/6 local browser tests on installed Edge. Pinned Chromium browser CI 49466429861 and syntax CI 49466429863 were queued at first observation. Live examples still need the approved isolated Development route.
- The dev test environment must be verified as isolated before running data-backed browser actions. The public health check is the only live API evidence. No authenticated calls or writes have run.
- Web6Site e1f33c5 passed 26/26 local browser checks across desktop and mobile Edge. The public health spec was excluded from this repeat because it already passed independently.
- Web6Site 2f48f05 configures three CI jobs with nine Playwright projects and stores screenshot PNGs alongside JSON and failure traces. Local Edge captured 33/33 screens across all sizes. A real read-only dev health check at each size verified the spinner, the disabled button, the waiting text, the success text and re-enabled button. A Playwright route held each real request briefly to observe the UI, then forwarded it unchanged. No hosted write ran. Firefox and WebKit are pending CI.
- Native BRAID build and test used the isolated worktree, pinned source dependencies and task-owned build output. Removed the .NET artifacts and temporary sibling source snapshots after the build. Initialized pinned submodule checkouts remain for active work. Native CI run 49470685000 passed. The read-only BRAID candidate remains on the work branch pending scoped integration. Replacement Chromium CI run 49471078846 was queued at first observation.
- Removed the historical HTML fixture, test dependency installs, browser output and temporary Chromium download directory after local attempts. The OASIS and Web6Site worktrees and Web6Site bare repository are retained for active work. No containers or hosted test data have been created.
