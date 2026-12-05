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
