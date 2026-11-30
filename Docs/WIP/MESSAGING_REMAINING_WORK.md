# Messaging: remaining work ledger

Updated 29 November 2026. Owner request: finish all of it without stopping.

## Done
- WEB4 `api/messaging` (idempotent send, receipts, sync, groups, realtime), on Development and master.
- Edge.NearbySync and Edge.Messaging, in the solution; WebAPI builds and hub tests pass.
- SDK 2.1.0 and six UI libraries on `main`; OPORTAL (`dev` and `main`) and STARNET (`main`) use the shared view.

## Remaining, in order
1. End-to-end content encryption. Design: each device holds an ECDH P-256 key pair; WEB4 keeps a per-avatar public
   device-key directory (publish, list, revoke); content is AES-256-GCM with a per-message key wrapped for every
   recipient and sender device; the server and relays only see the `oasis-e2e:v1:` envelope. Needs Core manager,
   controller and tests; SDK engine and tests; Edge.Messaging and tests with a shared cross-language vector; every
   API surface listed in AGENTS.md.
2. Android and iOS `IBleGattPort` shims (compile in CI; radio behaviour needs real devices).
3. Add Edge.NearbySync and Edge.Messaging to the Unity package build; it ships with the next real global release.
4. Our World: mount the messaging service in the Unity client.
5. HerzApp: no repository exists; wire it when David names one.
6. Physical device tests (David, G2).
