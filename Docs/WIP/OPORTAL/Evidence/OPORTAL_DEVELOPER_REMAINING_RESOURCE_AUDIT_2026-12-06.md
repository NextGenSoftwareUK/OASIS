# Developer Portal framework matrix and remaining resources

| Developer Portal area | Verified / listed |
| --- | ---: |
| Framework component matrix | 814/814 |
| Other Developer Portal controls | 340/346 |
| Total | 1154/1160 |

The framework matrix includes 592 distinct framework-source destinations, 114 component-name controls and 108 additional framework controls that share destinations. All have accepted browser receipts. [Visible resource audit](OPORTAL_VISIBLE_DEVELOPER_RESOURCES_AUDIT_2026-12-06.md) [Shared framework receipts](OPORTAL_HOSTED_SHARED_FRAMEWORK_CELL_LINKS_2026-12-06.md) [Component-name receipts](OPORTAL_HOSTED_COMPONENT_NAME_LINKS_REMAINING_2026-12-06.md)

All fifteen demo controls played in the regular Windows browser. Hosted CI also verified fourteen exact repository-list and documentation controls, four exact NuGet and site controls, and four exact reference-document controls. The static Ecosystem illustration is displayed content. Its ten neighboring clickable diagrams have their own hosted evidence. [Device playback](OPORTAL_DEVICE_DEVELOPER_DEMO_PLAYBACK_2026-12-06.md) [Hosted resource lists](OPORTAL_HOSTED_DEVELOPER_RESOURCE_LIST_2026-12-06.md) [NuGet and site controls](OPORTAL_HOSTED_DEVELOPER_NUGET_AND_SITE_CONTROLS_2026-12-06.md) [Reference documents](OPORTAL_HOSTED_DEVELOPER_REFERENCE_DOCS_2026-12-06.md)

The final sweep verified fourteen exact developer-facing documentation actions that share destinations with other portal links. [Quick documentation receipts](OPORTAL_HOSTED_DEVELOPER_QUICK_DOCUMENTATION_2026-12-06.md)

| Open group | Count | Exact controls |
| --- | ---: | --- |
| Public site DNS or canonical alias | 2 | [OPORTAL-React LIVE](https://react.oportal.oasisomniverse.one) · [⚛️ React Portal LIVE](https://react.oportal.oasisomniverse.one) |
| Companion live deployments | 3 | [🅰️ Angular — GHN SOURCE](https://github.com/NextGenSoftwareUK/Global-Healing-Network-Angular) · [💚 Vue — NoahsArk SOURCE](https://github.com/NextGenSoftwareUK/NoahsArkAnimalRescueNetwork-Vue) · [🔥 Svelte — JLA SOURCE](https://github.com/NextGenSoftwareUK/Justice-League-Academy-Svelte) |
| Desktop Contact draft | 1 | CONTACT (mailto:enquiries@nextgenworld.co.uk) |

Three private source controls are temporarily hidden and excluded from the active inventory. [Hosted visibility evidence](OPORTAL_HOSTED_PRIVATE_REPOSITORY_LINKS_HIDDEN_2026-12-06.md)

<!-- Historical inventory entry retained while the links are hidden.
| Source repositories awaiting public access or a replacement | 3 | [OPORTAL-JS GitHub](https://github.com/NextGenSoftwareUK/OPORTAL-JS) · [STARNET GitHub](https://github.com/NextGenSoftwareUK/STARNET) · [📁 OPORTAL-JS Repo](https://github.com/NextGenSoftwareUK/OPORTAL-JS) |
-->

[GraphQL results](OPORTAL_HOSTED_DEVELOPER_GRAPHQL_2026-12-04.md) [OpenSea hosted results](OPORTAL_HOSTED_WINDOWS_OPENSEA_FOLLOWUP_2026-12-06.md) [Owner actions](../../Release%20and%20Status/ACTIONS-FOR-DAVID.md)

The main OASIS directory still advertises the historical paths. OPORTAL now serves the fourteen legacy archives locally. [Verified downloads](OPORTAL_HOSTED_LEGACY_SDK_DOWNLOADS_2026-12-06.md) The pinned STAR code contains the SDK sources. The manifest-named SSO pack, Python, both Rust crates and both Unity packages returned HTTP 404 from the public registries checked. The public STAR ODK runtime release lists CLI installers and runtime archives rather than standalone SDK assets. [Official OASIS directory](https://www.oasisomniverse.one/) [STAR ODK runtime release](https://github.com/NextGenSoftwareUK/OASIS/releases/tag/STAR-ODK-Runtime-v4.2.0)

Source follow-up. The exact Angular, Vue and Svelte repositories are all accessible through Git. The Angular README documents a localhost development server. None of the three default branches has a Vercel or Netlify deployment file or a GitHub Actions deployment workflow. These sources identify the clients but do not supply a public endpoint for the LIVE controls.

Hosted OPORTAL dev `deee7cf31d` renders SOURCE on the three companion repository cards. The exact links resolve to their public GitHub repositories. The live deployments still need verified destinations.

React deployment build follow-up. A clean checkout of the exact OPORTAL-React app at `0ffcf0a7d40c` installed its dependencies, then Vite failed on JSX distributed in `ProviderDropdown.js` in the published React component package. A narrowly scoped transform progressed to an undeclared `@oasisomniverse/web4-api` import. Adding official SDK version `2.2.0` progressed to a missing `../../assets/images/dummy-logo.svg` import in the same package. Both trials were disposable and the exact React app built no deployable output. The two LIVE cards still require a successful app build and the canonical alias.

The upstream React library at `ffa9902` declares version 1.3.0 and the WEB4 SDK, and contains the SVG in Git. Its npm files list still includes only `src/components`, so a normal package omits the tracked `src/assets`. A disposable repack including real assets together with an app JSX transform cleared those errors, then exposed a mismatched named `StarField` export. The owner action remains a passing published package and exact deployed app.

React import contract follow-up. The exact app imports 33 public component names. The 1.3.0 source package exports 20 of those names after the StarField, NavBar and ProviderDropdown fixes. Ten missing names have direct implementation files. SideNav, AvatarProfile and KarmaPanel have no matching implementation by name in either repo. The existing Sidebar, Avatar and Karma components have different prop contracts. The app passes only config, while the source implementations require sidebar state and callbacks or popup state and callbacks. A simple alias would not preserve behavior. The exact build reaches app import validation and fails on SideNav. No production bundle was generated.

The hosted portal at `ec500b1c` labels the three private sources RESTRICTED. Each exact card opened GitHub sign-in with the intended repository return target. Authorized GitHub API reads confirmed that OPORTAL-JS and STARNET remain private and permitted for the authorized account. An authenticated browser read-through remains open.

The real npm tarballs for React SDK 1.0.0, 1.1.0 and 1.2.0 exposed 20 of the exact app’s 33 imported component names in each public entry point. Selecting an earlier published version cannot supply the 13 missing imports. The React live actions still need a compatible package and deployment.

## Exact companion production builds

Each build used its committed npm lockfile and exact public client source. These are compilation results, separate from hosted browser acceptance.

| Companion | Source | Result |
| --- | --- | --- |
| Global Healing Network Angular | `47e1601b4abf` | Build emitted the entry HTML. Existing SCSS budget warnings. |
| Noah’s Ark Vue | `53edb34f29e2` | Build stopped at vue-tsc 1.8.27 against locked TypeScript 5.9.3. No entry HTML. |
| Justice League Academy Svelte | `a5e1a6336cd3` | Build emitted HTML, but the plugin reported undefined rendered components including StarField and NavBar, although the source imports both. It also reported missing verbatimModuleSyntax. Hosted readiness still needs validation. |

All owned checkouts, package caches and build outputs were removed. The three live deployment checks remain open.

Disposable correction checks also emitted production entry HTML for both remaining clients. Svelte used TypeScript verbatimModuleSyntax and no longer reported undefined components, with an existing accessibility warning remaining. Vue used vue-tsc 3.4.0 with TypeScript 5.9.3, read the avatar ID from the SDK login session, and read the numeric karma result from the response envelope. A separate authorized dev WEB4 read confirmed the numeric result shape. No companion source branch or deployment was changed.

The three official ecosystem links for [Global Healing Network](https://globalhealingnetwork.oasisomniverse.one/), [Noah’s Ark](https://noahsark.oasisomniverse.one/), and [Justice League Academy](https://justiceleagueacademy.oasisomniverse.one/) returned HTTP 200. Their root HTML is a marketing page without the matching framework entry scripts or an app launch link. These are existing ecosystem destinations. The exact Angular, Vue and Svelte hosted client checks remain open.

The exact Angular `47e1601b4abf`, Vue `53edb34f29e2`, and Svelte `a5e1a6336cd3` sources each hard-code the production WEB4 API in their primary service and the email verification, password reset, and avatar search paths. The development previews need a shared configurable WEB4 origin that those paths use. No dev credential was submitted to the production origin.

The Angular companion’s disposable build opened on loopback with production WEB4 origins replaced by dev WEB4. Its Connect Avatar form returned the generic login failure. Retesting a second disposable build that used the SDK session avatar ID and numeric Karma response still returned that failure. Using the same locked SDK 2.0.2 against dev WEB4 outside the browser produced a valid session and a numeric Karma read, and the native authenticate preflight returned HTTP 204. The companion browser path remains open. Both preview processes and the disposable checkout were removed.

The signed-in WEB10 GraphQL Run query action passed on the shipping Developer Portal. The remaining control count is 9. [Hosted WEB10 evidence](OPORTAL_HOSTED_DEVELOPER_GRAPHQL_2026-12-04.md)
