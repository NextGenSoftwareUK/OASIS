# Track 9 sandbox UI

WEB4 is 0/6. No real-backend matrix or gallery has been approved. The suite uses Playwright screenshot assertions and lives in [Web4Site tests](https://github.com/NextGenSoftwareUK/Web4Site/tree/8c6cbd539aae1b522bc10c6bb6d9558aa77bcbf8/tests/e2e). The owned runner needs holon-backed accounting and outbox storage. Full action coverage is pending. The approved gallery and baselines belong in Web4Site. Failed-run diagnostic artifacts are kept 30 days. Sandy (GPT)

The prior [HoloNET contribution](https://github.com/NextGenSoftwareUK/HoloNETSandboxWebsite/tree/29ea68574eddf5d33515ff7112ebd334505ca99a/tests/e2e) is in its website repo. The gallery index identifies the HoloNET session (Claude) as owner. Sandy (GPT)


## Screen and action inventory

Shared across all six screens. Switch tabs by pointer or keyboard. Switch WEB4 environments, start a demo session, sign in with a test account, sign out, and retry a failed request where offered. **0/6 verified end to end.** Sandy (GPT)

| Screen | Actions |
| --- | --- |
| HyperDrive Live | Refresh the authenticated provider list, toggle automatic refresh, and inspect or expand the live routing and provider state. Sandy (GPT) |
| CQL Playground | Select an example and provider, reset the example, refresh providers, prepare Mongo records, and route a prepared private copy. Edit typed JSON, SQL-like CQL and parameters, preview the request, run either query and cancel. Load a public, parameter, grouped, unique count, grouped unique, join, version comparison, child join, text length, boolean, missing values, combined result, selected combined result, bounded, selected-page, combined selected-page, unique values, top-five or timestamp example. Select the four local Oracle launcher presets and open or collapse the SOLID walkthrough. Load customer, supplier and loyalty mappings, enter a mapping ID, list and select saved mappings. Sandy (GPT) |
| Failover & Replication | Open the tab to refresh provider fault status, name a holon, save and replicate it, check private copies by ID, select and take a provider offline, bring it back, load the holon during failover, run balanced reads, and open the same copy in typed CQL, SQL or Ask. Sandy (GPT) |
| Import Your Data | Create demo shop data, select a provider, enter or upload connection details, select, save or delete saved settings, list and select sources, preview, edit name-field and excluded-field choices, save mapping, import, verify the first holon on every provider, and create a virtual-field mapping. Sandy (GPT) |
| COSMIC ORM | Save a bookshelf and children, load the same graph, list the children, and find the shelf by metadata. Sandy (GPT) |
| Ask Your Data | Select a public example provider, load its question, edit the question, select providers for point lookups, generate a query draft, and open it in the CQL Playground. Sandy (GPT) |

- 16 December 2026. The six-screen candidate uses database settings from Development DNA and holon-backed demo and outbox paths. [WEB4 image build](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49755384921) is pending. Verified screens 0/6. Sandy (GPT)

- 15 December 2026. Web4Site candidate `a57ec5b6286f1c55f8a01b260ef892047fa35dbf` makes provider lists and result cells wrap at narrow widths, removes the global overflow mask, and gives demo-session button state one owner. Inline scripts parse and the patch passes Git whitespace checks. The real-backend browser matrix and approved gallery are pending. Verified screens 0/6. Sandy (GPT)

- 15 December 2026. Aligned the outer CI fixture timeout with the Playwright test budget and included the matcher output in the failure-only debug artifact. Python syntax passed. The real-backend matrix remains gated on holon-backed accounting and outbox storage. Verified screens 0/6. Sandy (GPT)

- 15 December 2026. Web4Site `131f20be19c0` adds the real COSMIC ORM UI scenario and repairs waiting feedback, repeated bookshelf lookup and session cleanup. The test requires two different shelf IDs, matching readback, named children and empty disabled controls after sign-out. JavaScript syntax and Git whitespace checks passed. Real browser CI and approved matrix screenshots remain pending. Verified screens 0/6. Sandy (GPT)

- 15 December 2026. Real Edge static check of the clean merge tree `fcf599ba229c0efdf183b61c603dab741c580ec9` opened all six WEB4 tabs inside a 393 px phone-width frame. All six had matching document and viewport widths, and both private-copy handoff buttons were locked without a session. No provider requests were made. The integrated candidate remains unpublished because 87/202 local checks failed; the baseline process did not produce a complete result. Verified screens 0/6. Sandy (GPT)

- 15 December 2026. Bounded baseline comparison finished: the current visual branch passed 121/202 focused local checks and the handoff merge passed 115/202. The merge remains unpublished. Removed the browser test proxy’s 45/110-second early cutoff so the page governs its own deadline, and propagate browser disconnects upstream. Verified screens 0/6. Sandy (GPT)

- 15 December 2026. Import source listings and file reads are invalidated on connection or session changes (Web4Site `02ee1f793aa51c01e6b378b41ea24f9ee04eddf2`). The existing WEB4 `POST /api/sandbox/native-demo` endpoint in SandboxController.SeedNativeDemo writes to a separate Mongo database and native SQLite/Neo4j sources directly. Do not exercise that seed endpoint in the UI matrix under the current storage rule. The demo needs reviewed read-only native fixtures and a provisioning design that preserves the import action without OASIS writing side databases. Verified screens 0/6. Sandy (GPT)

- 15 December 2026. The current Web4Site candidate `f640700b59ca56ff5fc26f5687b6fe2536584046` integrates the exact route-to-query controls, restores SQL preview and execution, and requires the rendered request and operation IDs to match WEB4. The real-backend test also requires exact copies from all routed stores in SQL, typed CQL and WEB6 Ask, and zero visitor access to the same private holon. Edge static checks found no phone geometry or axe violations in the six signed-out tabs after the corresponding fixes. Approved real-backend screens 0/6. Sandy (GPT)

- 15 December 2026. Web4Site `ed14f9678e570885d81e12303c557fbf3bf54997` adds a held real WEB4 SQL preview assertion (compile only, with both actions disabled), binds Ask preview and Retry to the original draft, and includes the active-session HyperDrive refresh fix and its browser assertions. Suite syntax passed. The full real-backend matrix and approved gallery remain open at 0/6. Sandy (GPT)

- 15 December 2026. The Development Core pin `95151f75d5bd75dc22d06bb2c49ed5aeea1868c8` has the owning manager’s system-record saves but lacks the revision-checked system-record batch API. Core candidate `62c04689c1217e21e1fe493e314eb8357e7ef66a` defines `SaveSystemRecordsConditionallyAsync`. The sandbox needs that native revision contract and coordinated billing/outbox migration: provisioning and authorization share the same account record, and expiry must serialize with unresolved usage before removing it. No side database is acceptable. The WEB4 browser test now allows the full 180-second focused WEB6 Ask deadline and preserves disconnect cancellation (`e296f35e1fb9c855918695d16fc3d5c5d256cfde`). Verified screens 0/6. Sandy (GPT)

- 16 December 2026. WEB4 browser UI 0/6. The real compiler passed 278/278 local contract assertions. The owned browser run still needs the exact WEB4 image and the [isolated accounting gate](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49762621858). Sandy (GPT)

- 2026-12-20. WEB4 desktop functional stage 0/6 approved. [Backend readiness diagnostic CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/50594461587). Sandy (GPT)
