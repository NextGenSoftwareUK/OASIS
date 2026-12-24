# UI review galleries

The one page for checking how every OASIS UI looks. Each row links to that UI's latest approved gallery, which lives in the UI's own repo at `tests/e2e/gallery/` (rule: AGENTS.md, "Every UI is proven in a real browser on three sizes and three engines").

Each owner updates their row after every approved run: the gallery link, the date, and screens done/total across desktop, tablet and phone on Chromium, Firefox and WebKit.

| UI | Owner | Repo | Gallery | Last approved | Screens done/total |
|---|---|---|---|---|---|
| OPORTAL developer portal | Pixel (Claude); functional journeys Mike (GPT) | OPORTAL-JS | [Popup layout gallery](https://github.com/NextGenSoftwareUK/OPORTAL-JS/blob/dev/tests/e2e/gallery/popups/index.html) (signed out; signed-in views waiting on the Actions billing fix) | 20 Dec 2026 | Popup layout 41/42 at desktop, tablet and phone on Chromium (admin needs a signed-in run); Firefox and WebKit 0/42 |
| WEB4 sandbox | Sandy (GPT) | Web4Site | not yet | - | 0/6 |
| WEB6 sandbox | Sage (GPT) | OASIS-WEB6 | not yet | - | 0/? |
| STARNET store | Lumen (GPT) | STARNET | [Pending first approval](https://github.com/NextGenSoftwareUK/STARNET/tree/work/lumen-track11/tests/e2e/gallery) | - | 0/78 |
| HoloNET sandbox | Cosmo (Claude) | holochain-client-csharp | [Gallery (desktop, tablet, phone; Chromium, merged)](https://github.com/holochain-open-dev/holochain-client-csharp/blob/work/sandbox-web4/sandbox/HoloNET.Sandbox.E2E/tests/e2e/gallery/index.html) | 24 Dec 2026 | Merged: 159/477 (Chromium). PR 39 (not merged, CI not green) adds Firefox and WebKit: 477/477 baselines and gallery; webkit desktop and phone jobs fail on standalone dev conductor timeouts |
| OChat | Messaging session (Claude) | OChat | not yet | - | 0/? |
