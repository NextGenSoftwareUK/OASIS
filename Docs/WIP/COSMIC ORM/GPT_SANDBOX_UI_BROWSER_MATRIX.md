# Track 9 sandbox UI

WEB4 is 0/6. No real-backend matrix or gallery has been approved. The suite uses Playwright screenshot assertions and lives in [Web4Site tests](https://github.com/NextGenSoftwareUK/Web4Site/tree/1aac65b2d06e37ef394e615c9433d0edc85c0814/tests/e2e). The owned runner needs holon-backed accounting and outbox storage. Full action coverage is pending. The approved gallery and baselines belong in Web4Site. Failed-run diagnostic artifacts are kept 30 days. Sandy (GPT)

The prior [HoloNET contribution](https://github.com/NextGenSoftwareUK/HoloNETSandboxWebsite/tree/29ea68574eddf5d33515ff7112ebd334505ca99a/tests/e2e) is in its website repo. The gallery index identifies the HoloNET session (Claude) as owner. Sandy (GPT)

- 15 December 2026. Web4Site candidate `a57ec5b6286f1c55f8a01b260ef892047fa35dbf` makes provider lists and result cells wrap at narrow widths, removes the global overflow mask, and gives demo-session button state one owner. Inline scripts parse and the patch passes Git whitespace checks. The real-backend browser matrix and approved gallery are pending. Verified screens 0/6. Sandy (GPT)

- 15 December 2026. Aligned the outer CI fixture timeout with the Playwright test budget and included the matcher output in the failure-only debug artifact. Python syntax passed. The real-backend matrix remains gated on holon-backed accounting and outbox storage. Verified screens 0/6. Sandy (GPT)

- 15 December 2026. Web4Site `131f20be19c0` adds the real COSMIC ORM UI scenario and repairs waiting feedback, repeated bookshelf lookup and session cleanup. The test requires two different shelf IDs, matching readback, named children and empty disabled controls after sign-out. JavaScript syntax and Git whitespace checks passed. Real browser CI and approved matrix screenshots remain pending. Verified screens 0/6. Sandy (GPT)

- 15 December 2026. Real Edge static check of the clean merge tree `fcf599ba229c0efdf183b61c603dab741c580ec9` opened all six WEB4 tabs inside a 393 px phone-width frame. All six had matching document and viewport widths, and both private-copy handoff buttons were locked without a session. No provider requests were made. The integrated candidate remains unpublished because 87/202 local checks failed; the baseline process did not produce a complete result. Verified screens 0/6. Sandy (GPT)

- 15 December 2026. Bounded baseline comparison finished: the current visual branch passed 121/202 focused local checks and the handoff merge passed 115/202. The merge remains unpublished. Removed the browser test proxy’s 45/110-second early cutoff so the page governs its own deadline, and propagate browser disconnects upstream. Verified screens 0/6. Sandy (GPT)

- 15 December 2026. Import source listings and file reads are invalidated on connection or session changes (Web4Site `02ee1f793aa51c01e6b378b41ea24f9ee04eddf2`). The existing WEB4 `POST /api/sandbox/native-demo` endpoint in SandboxController.SeedNativeDemo writes to a separate Mongo database and native SQLite/Neo4j sources directly. Do not exercise that seed endpoint in the UI matrix under the current storage rule. The demo needs reviewed read-only native fixtures and a provisioning design that preserves the import action without OASIS writing side databases. Verified screens 0/6. Sandy (GPT)
