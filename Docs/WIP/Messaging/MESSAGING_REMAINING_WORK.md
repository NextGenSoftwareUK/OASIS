# Messaging: remaining work ledger

Updated 30 November 2026.

## Done
- WEB4 `api/messaging`, Edge.NearbySync, Edge.Messaging, SDK, six UI libraries, OPORTAL and STARNET.
- End-to-end content encryption: device-key directory (REST, gRPC, GraphQL, MCP, SDK, Postman), JavaScript engine and
  .NET Edge, checked against one shared test vector. Opt-in.
- .NET Android and iOS Bluetooth ports (`Edge.NearbySync.Ble`). Compile only.
- Unity: messaging assemblies added to the Edge package build, `OASISEdgeUnityMessaging` component, compiled against
  Unity 2022.3.

## Remaining
1. Promote to OASIS `master` through the normal release (Development carries many other changes).
2. Next real Edge package release, then add the component beside the host in Our World
   (`Assets/_Game/Scripts/OASISIntegration/OurWorldEdgeRuntime.cs`) and verify in the Unity editor.
3. Device tests for Bluetooth and Unity AES-GCM support (David, G2).
4. HerzApp: no repository exists yet.
5. npm trusted publishing (David, G3), then publish the UI libraries.
6. Safety-number verification for device keys; a CI job that compiles the Bluetooth project.
