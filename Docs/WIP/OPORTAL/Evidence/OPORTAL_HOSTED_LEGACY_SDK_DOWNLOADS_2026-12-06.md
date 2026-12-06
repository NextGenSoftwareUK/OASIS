# Hosted legacy SDK downloads

All fourteen SDK buttons on the shipping Developer Portal produced a browser download event on OPORTAL dev `dfbf700f`. Every corresponding hosted URL returned HTTP 200 and byte-for-byte matched the ZIP created from STAR ODK pin `b3816fd31959d3b32103394d90890c6e4de33b16`. The ZIPs collectively contain 45 source, descriptor and documentation files. Package installation is outside this download check. [Portal CI](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/47650746184)

| Archive | Hosted download |
| --- | --- |
| oasis-avatar-sso-sdk-angular | [ZIP](https://dev.oportal.oasisomniverse.one/downloads/legacy-sdks/oasis-avatar-sso-sdk-angular.zip) |
| oasis-avatar-sso-sdk-nextjs | [ZIP](https://dev.oportal.oasisomniverse.one/downloads/legacy-sdks/oasis-avatar-sso-sdk-nextjs.zip) |
| oasis-avatar-sso-sdk-pack | [ZIP](https://dev.oportal.oasisomniverse.one/downloads/legacy-sdks/oasis-avatar-sso-sdk-pack.zip) |
| oasis-avatar-sso-sdk-react | [ZIP](https://dev.oportal.oasisomniverse.one/downloads/legacy-sdks/oasis-avatar-sso-sdk-react.zip) |
| oasis-avatar-sso-sdk-svelte | [ZIP](https://dev.oportal.oasisomniverse.one/downloads/legacy-sdks/oasis-avatar-sso-sdk-svelte.zip) |
| oasis-avatar-sso-sdk-vanilla | [ZIP](https://dev.oportal.oasisomniverse.one/downloads/legacy-sdks/oasis-avatar-sso-sdk-vanilla.zip) |
| oasis-avatar-sso-sdk-vue | [ZIP](https://dev.oportal.oasisomniverse.one/downloads/legacy-sdks/oasis-avatar-sso-sdk-vue.zip) |
| oasis-web4-python-sdk | [ZIP](https://dev.oportal.oasisomniverse.one/downloads/legacy-sdks/oasis-web4-python-sdk.zip) |
| oasis-web4-rust-sdk | [ZIP](https://dev.oportal.oasisomniverse.one/downloads/legacy-sdks/oasis-web4-rust-sdk.zip) |
| oasis-web4-unity-sdk | [ZIP](https://dev.oportal.oasisomniverse.one/downloads/legacy-sdks/oasis-web4-unity-sdk.zip) |
| oasis-web4-unreal-sdk | [ZIP](https://dev.oportal.oasisomniverse.one/downloads/legacy-sdks/oasis-web4-unreal-sdk.zip) |
| oasis-web5-star-rust-sdk | [ZIP](https://dev.oportal.oasisomniverse.one/downloads/legacy-sdks/oasis-web5-star-rust-sdk.zip) |
| oasis-web5-star-unity-sdk | [ZIP](https://dev.oportal.oasisomniverse.one/downloads/legacy-sdks/oasis-web5-star-unity-sdk.zip) |
| oasis-web5-star-unreal-sdk | [ZIP](https://dev.oportal.oasisomniverse.one/downloads/legacy-sdks/oasis-web5-star-unreal-sdk.zip) |

OPORTAL dev `c136cea1` adds a deterministic rebuild command. Its check and write modes reproduced the existing archive bytes at the pinned revision. [Packaging commit CI](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/47651848938). The opt-in Global OASIS Release update is tracked in [PR 538](https://github.com/NextGenSoftwareUK/OASIS/pull/538).
