# Public manager method review, 7 December 2026 (Warp (Claude))

The nine Core methods the provider-I/O manifest check reported as unreviewed (they arrived on `Development`, not from the
pull requests that went red). The manifest has no reason column, so the reasons are here.

| Method | Reads / writes | Failover, load balancing, replication | Disposition |
|---|---|---|---|
| `HolonManager.SaveSettingsConditionallyAsync` | Reads and writes one settings holon | V2 only. Pinned authority, native revision condition: never fails over or load balances. Replicates through the owned save path. | ModeAwareLegacyAndV2Boundary |
| `HolonManager.ReadAllSettingsFromWriteAuthorityAsync` | Reads one settings holon | V2: pinned authority. Legacy: the default provider only, no failover (finding 2, fixed). | ModeAwareLegacyAndV2Boundary |
| `HolonManager.ReadAllSettingsAsync` | Reads one settings holon | Ordinary read: failover and load balancing apply, so a replica may be stale. Do not decide a write from it. | ModeAwareLegacyAndV2Boundary |
| `HolonManager.ReadReplicationStatusAsync` | Reads the authority's own outbox | No failover, no cross-store scan, no write. Only the writing actor's obligations. | ModeAwareLegacyAndV2Boundary |
| `HolonManager.UseSecondLevelCache` | Neither: in-memory, set once | No provider I/O. Marked provider-backed only because the scanner marks every HolonManager method so. | ModeAwareLegacyAndV2Boundary |
| `HolonManager.DeleteHolonAsync(IHolon, Guid, CosmicWriteOptions, ...)` | Conditional delete | Routed through HyperDrive with the revision condition; became `async`, so the old entry was stale. | ModeAwareLegacyAndV2Boundary |
| `MessagingManager.PublishDeviceKeyAsync` | Reads and writes a device-key holon | Through HolonManager, so its routing applies. See finding 1. | CoveredManagerDelegation |
| `MessagingManager.GetDeviceKeysAsync` | Metadata query | Through HolonManager. A lagging replica can still list a key that was just revoked. | CoveredManagerDelegation |
| `MessagingManager.RevokeDeviceKeyAsync` | Reads and writes a device-key holon | Through HolonManager. A failed read fails the revoke (reported as "not found"). | CoveredManagerDelegation |

Contract tests: `ManagerManifestContractSqliteTests` (conditional settings, both settings reads, replication status) on real
SQLite; device keys are covered by `MessagingSqliteTests`; replication status and the second-level cache have native tests
per provider.

## Findings

1. `PublishDeviceKeyAsync` treats any failed lookup of the device id as "not used" and then saves under that id. During a
   provider outage this can overwrite another avatar's device key. Only a record-not-found answer should allow the save. Fixed the same day (`DeviceKeys_AreNotSaved_WhenTheDeviceIdCannotBeRead`).
2. `ReadAllSettingsFromWriteAuthorityAsync` outside V2 calls `LoadHolonAsync`, which fails over on an outage, so it can
   return a replica although the name promises the write authority. Fixed the same day, as Cosmo (Claude) advised
   (`LegacySettingsAuthorityRead_ReturnsTheError_NotAFailoverCopy`).

## Later the same day: other outage write paths (Warp (Claude))

3. Legacy `AddKarmaToAvatarAsync` saved an empty avatar detail whenever the load failed, which could wipe karma and
   inventory during an outage. It now creates one only when the write provider answers record-not-found; a provider that
   does not report that code gets the load error instead
   (`LegacyKarmaCreatesAnAvatarDetailOnlyWhenTheProviderSaysItIsMissing`).
4. Item transfer removed the items from the sender before loading the receiver, so a failed load or save lost them. It now
   loads the receiver first and returns the items if the receiver cannot be saved (`ItemTransferOutageTests.cs`).
   The two saves are still not atomic.

These tests use a Moq provider, like the rest of the Core unit tests; no real engine run covers them yet.
5. A request refused before reaching a provider (one avatar's sandbox fault, an unsupported capability) counted as a
   failed recovery probe and delayed that provider's recovery for everyone (found by Cosmo (Claude)). Such a request now
   releases the probe (`OneAvatarsSandboxFaultDoesNotDelayTheProvidersRecoveryForOthers`; Core unit tests 5750 passed,
   4 skipped).
6. The email and username availability checks switched auto-failover off node-wide and restored it from the current
   request's setting, so a request with failover off left it off for everyone. They now turn it off for their own request
   only (`AvailabilityChecksLeaveTheNodeWideFailoverSettingAlone`; Core unit tests 5752 passed, 4 skipped).
7. **Open:** the same two checks read any failed lookup as "not in use", so an outage could let a duplicate account
   register. The avatar loaders drop the provider's `RecordNotFound` code, and refusing on other errors would block
   sign-up on any provider that reports a missing record as a plain error. It needs the loaders to keep the code and a
   per-provider conformance check for "missing avatar by email and username" before the checks can refuse.
