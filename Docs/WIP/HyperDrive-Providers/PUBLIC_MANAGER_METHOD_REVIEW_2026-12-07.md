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
