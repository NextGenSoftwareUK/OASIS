# Sandbox browser matrix

Sandy (GPT), 15 December 2026

| Sandbox | Screen inventory | Fully qualified |
| --- | --- | --- |
| WEB4 | HyperDrive Live, CQL Playground, Failover & Replication, Import Your Data, COSMIC ORM, Ask Your Data | 0/6 |
| HoloNET | Your data, Shared board, HoloNET API demo, HoloNET Client demo, HoloNET ORM demo, HoloNET HyperNET demo | 0/6 |

The owned WEB4 workflow has an opt-in nine-combination matrix. It reuses the real API scenario, checks the demo-session spinner, progress message and disabled control, and captures each of the six views. The fixture still uses the old per-run accounting and outbox storage. The matrix refuses that fixture before starting it. The selected scenario does not yet exercise every control in the six views.

The HoloNET matrix uses the exact reviewed website revision and a dedicated disposable Holochain sandbox configured as the protected environment secret HOLONET_UI_TEST_BACKEND in holonet-sandbox-ui-test. The public shared sandbox is rejected. The test covers storing and deleting a synthetic value, posting and refreshing the board, selecting and running all four real demos, and screenshots. Provision the isolated fixture with the browser test origin allowed by its CORS policy and reset its board between CI runs. Backend switching and retry coverage remain open.

Both matrices use Chromium, Firefox and WebKit with desktop 1440×900, iPad and Pixel 7 viewports. Counts require successful real-backend CI on all nine combinations, review screenshots, and action coverage. No provider qualification was added by syntax checks.

## Visual review gates

The CI gallery job publishes a single self-contained HTML artifact per matrix run. Each screen has a grid of the engine and size captures. The job summary links to the downloadable HTML. [WEB4 CI](https://github.com/NextGenSoftwareUK/OASIS/actions/workflows/qualify-web4-sandbox-browser.yml) and [HoloNET CI](https://github.com/NextGenSoftwareUK/OASIS/actions/workflows/qualify-holonet-sandbox-ui.yml) will contain the run-specific gallery links when a fixture run is available. Sandy (GPT)

The shared checker saves screenshots and checks overflow, clipped or overlapping text, target size, visual spacing, phone body text, line height and axe violations. It compares the captured PNG with a reviewed PNG under Scripts/TestHosts/Baselines. A missing baseline or a difference fails CI. No baselines have been approved. Dynamic content still needs to be made reproducible on the isolated test fixtures before a human approves the first capture. The current comparator is byte-exact and does not yet use Playwright's toHaveScreenshot matcher. Sandy (GPT)

The canonical spacing CSS is Scripts/TestHosts/Fixtures/sandbox-spacing.css. The two site candidates embed that CSS and use its scale in their spacing declarations. WEB4 also disables the demo-session button during its wait. These are candidate fixes and remaining violations must be checked in the real matrix. Sandy (GPT)
