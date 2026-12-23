# NextGenSoftware.OASIS.Edge.Messaging

Offline-first OASIS messaging for the Edge Runtime. See `Docs/Devs/EDGE_OFFLINE_MESSAGING.md`.

End-to-end encryption: `EdgeDeviceIdentity`, `EdgeMessageCrypto` (the `oasis-e2e:v1:` envelope, byte-compatible with
`@oasisomniverse/web4-api/messaging`) and `EdgeKeyFingerprint` (device-key safety numbers). Unit tests check both against
the shared vector `e2e-v1.json`; `NextGenSoftware.OASIS.Edge.Messaging.TestHarness` runs the whole flow with real keys.
