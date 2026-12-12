# OPORTAL release download routes — 4 December 2026

Hosted development HTTP readback against `dev.oportal.oasisomniverse.one`.
The checks used the redirect rules from portal dev `f8da93d71862c6efa698aa823a1d7f5775123a7f`.
All nine listed routes returned 307 with the exact configured Location. Every
GitHub destination returned 200 after following redirects.

| Route | Final landing page |
| --- | --- |
| /downloads/STARCLI | [STAR ODK Runtime 4.2.0](https://github.com/NextGenSoftwareUK/OASIS/releases/tag/STAR-ODK-Runtime-v4.2.0) |
| /downloads/OASISRuntime | [OASIS Runtime 6.0.0](https://github.com/NextGenSoftwareUK/OASIS/releases/tag/OASIS-Runtime-v6.0.0) |
| /downloads/OGEngineClient | [OGEngineClient Edge 2.1.1](https://github.com/NextGenSoftwareUK/OASIS/releases/tag/OGEngineClient-Edge-v2.1.1) |
| /downloads/ONODEManager | [ONODE Manager 1.0.1](https://github.com/NextGenSoftwareUK/OASIS/releases/tag/onode-manager-v1.0.1) |
| /downloads/ODOOM | [ODOOM 1.1.0](https://github.com/NextGenSoftwareUK/ODOOM/releases/tag/v1.1.0) |
| /downloads/OQuake | [OQuake 1.1.0](https://github.com/NextGenSoftwareUK/OQUAKE/releases/tag/v1.1.0) |
| /downloads/ODOOMEditor | [ODOOM Editor 1.0.0 Alpha](https://github.com/NextGenSoftwareUK/ODOOM-Editor/releases/tag/ODOOM_Editor_v1.0.0_ALPHA) |
| /downloads/OGEditorSDK | [ODOOM Editor 1.0.0 Alpha](https://github.com/NextGenSoftwareUK/ODOOM-Editor/releases/tag/ODOOM_Editor_v1.0.0_ALPHA) |
| /downloads | [OASIS releases](https://github.com/NextGenSoftwareUK/OASIS/releases) |

On the hosted dev Developer Portal, Microsoft Edge opened the eight explicit
product links in separate tabs through their production URLs. Each reached the
expected GitHub repository and had no opener. Four more links were clicked for
OIDE, ONODE Service, HoloNET Manager and HyperDrive Client. All four reached
the general OASIS releases listing, so their product downloads remain open.
The OGEditor SDK destination lists only the ODOOM Editor ZIP.

Portal dev `2c1b378cc6cc4ffa30d1c1f32ca1a8495f19c817` corrected the labels for
OGEngine Client, ODOOM and OQuake. Browser checks against the exact local
checkout and the hosted dev alias confirmed all 3/3 corrected labels and
opened their GitHub release destinations. Release asset downloads remain
open. No WEB4/WEB5/WEB6 calls, shared data requests or payments occurred.

## 6 December public OGEditor SDK cross-check

The product links on the official OGEngine and OASIS Omniverse sites both resolve to the public ODOOM Editor releases page. Its sole named release is ODOOM Editor v1.0.0 ALPHA. The OASIS repository separately contains the NativeAOT SDK project and its C header. The project emits a native shared library and declares version 1.0.0. The existing editor release does not establish a standalone SDK package or public SDK release URL. Leave the landing SDK action and both Developer Portal SDK links open for a published SDK package. [OGEngine site](https://ogengine.oasisomniverse.one/) [OASIS Omniverse site](https://www.oasisomniverse.one/) [Public editor release](https://github.com/NextGenSoftwareUK/ODOOM-Editor/releases) [SDK native source](https://github.com/NextGenSoftwareUK/OASIS/tree/master/OASIS%20Omniverse/OGEditorSDK/Native)

The public editor binary ZIP is 43,783,495 bytes. Its ZIP central directory was inspected by ranged HTTP reads only. The 544 entries contained neither the OGEditor SDK native library nor its C header. BuilderNative.lib and a Zandronum scripting header are editor dependencies. A public SDK package still needs its versioned native library and matching header. [Exact editor release](https://github.com/NextGenSoftwareUK/ODOOM-Editor/releases/tag/ODOOM_Editor_v1.0.0_ALPHA)

HoloNET Manager v3.1.0 remains open as a desktop installer. Both documented MSI URLs returned HTTP 404. NuGet serves the exact 3.1.0 package, while the inspected official 4.6.2 Manager ZIP contains the library, runtime configuration and content, with no MSI or EXE. Keep the desktop action open for the matching installer. [v3.1.0 release notes](https://www.nuget.org/packages/NextGenSoftware.Holochain.HoloNET.Manager/3.1.0) [Current official HoloNET release](https://github.com/holochain-open-dev/holochain-client-csharp/releases/tag/v4.6.2)

Both Developer OIDE controls continue to route to the general OASIS releases page. The OASIS ecosystem separately lists an OIDE v1.0.0 Alpha download and an OASIS IDE Marketplace extension. Following the exact landing Marketplace control displayed the official 404, matching the earlier hosted receipt. The extension cannot establish delivery for either OIDE download. The earlier hosted browser had credited the OGEditor SDK landing control based on HTTP 200 from the editor release. Inspection of the exact archive showed the SDK absent, so that one landing credit is removed. [Earlier ecosystem browser evidence](OPORTAL_HOSTED_ECOSYSTEM_LINKS_2026-12-04.md)

ONODE Service remains open as its own download. The public ONODE Manager release publishes desktop Manager installers. The Windows OASIS Runtime v6.0.0 ZIP contains the ONODE Core library but no separately named ONODE Service executable or installer across 763 entries. The public Edge release likewise lists runtime bundles. None establishes an ONODE Service v1.0.0 Alpha deliverable for the dedicated portal control. [OASIS Runtime](https://github.com/NextGenSoftwareUK/OASIS/releases/tag/OASIS-Runtime-v6.0.0) [ONODE Manager](https://github.com/NextGenSoftwareUK/OASIS/releases/tag/onode-manager-v1.0.1)

The tagged HyperDrive Client source is available to the workspace Git identity at v1.0.0 and v1.1.0. The public client releases page returns HTTP 404, and the portal download route redirects to general OASIS releases. A public copy of the intended standalone client artifact, or a public product-specific release location, is needed. The private repository does not need to be made public to publish the downloadable artifact. [Release orchestration](../../../Devs/GLOBAL_RELEASE_AUTOMATION.md)

Current release automation identifies OIDE v1.0.0 Alpha in the separate NextGenSoftwareUK/OIDE repository and documents desktop builds for Windows, Linux and macOS. The workspace Git identity found tags v1.0.0, v1.1.0 and v1.1.1. The public v1.0.0 release page and assets returned 404. Publish the appropriate OIDE artifacts in a public release before redirecting the two portal controls. [Canonical release documentation](../../../Devs/GLOBAL_RELEASE_AUTOMATION.md)

The separate IDE source tag names an Electron desktop app and its release workflow targets Windows EXE, Linux AppImage, and macOS DMG. Its public v1.0.0 release and expanded assets respond HTTP 404. The matching Open VSX coordinates for the VS Code control also respond HTTP 404. The desktop tag and installer workflow do not verify an extension or a public download.
