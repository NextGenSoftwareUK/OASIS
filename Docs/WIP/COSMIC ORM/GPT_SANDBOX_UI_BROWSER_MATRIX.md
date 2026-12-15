# Sandbox browser matrix

Sandy (GPT), 15 December 2026

| Sandbox | Screen inventory | Fully qualified |
| --- | --- | --- |
| WEB4 | HyperDrive Live, CQL Playground, Failover & Replication, Import Your Data, COSMIC ORM, Ask Your Data | 0/6 |
| HoloNET | Your data, Shared board, HoloNET API demo, HoloNET Client demo, HoloNET ORM demo, HoloNET HyperNET demo | 0/6 |

The owned WEB4 workflow has an opt-in nine-combination matrix. It reuses the real API scenario, checks the demo-session spinner, progress message and disabled control, and captures each of the six views. The fixture still uses the old per-run accounting and outbox storage. The matrix refuses that fixture before starting it. The selected scenario does not yet exercise every control in the six views.

The HoloNET matrix uses the exact reviewed website revision and a dedicated disposable Holochain sandbox configured as the protected environment secret HOLONET_UI_TEST_BACKEND in holonet-sandbox-ui-test. The public shared sandbox is rejected. The test covers storing and deleting a synthetic value, posting and refreshing the board, selecting and running all four real demos, and screenshots. Provision the isolated fixture with the browser test origin allowed by its CORS policy and reset its board between CI runs. Backend switching and retry coverage remain open.

Both matrices use Chromium, Firefox and WebKit with desktop 1440×900, iPad and Pixel 7 viewports. Counts require successful real-backend CI on all nine combinations, review screenshots, and action coverage. No provider qualification was added by syntax checks.
