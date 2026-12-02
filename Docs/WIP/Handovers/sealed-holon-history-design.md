# Sealed holon history: design note (DRAFT, for approval before the save path is touched)

Status 16 Nov 2026: nothing in OASIS has been changed yet. A git worktree `C:\Source\OASIS2-sealed` (branch `feature/sealed-holon-history`, from `dna/load-balancing-off`) exists for the work.

## 1. What I found (corrections to the brief)

- The audit-trail endpoint (`api/data/holon-audit-trail/{id}`, `DataController.AuditTrail.cs`) and the app-owner settings are on branch `dna/load-balancing-off` (newest, 16 Nov). They are NOT on `Development` or the branch checked out in `C:\Source\OASIS2` (`work/cosmic-cql-ton-public`, which also has many uncommitted changes from other sessions). I build on `dna/load-balancing-off`.
- `OASIS Architecture/NextGenSoftware.OASIS.API.Core` is a git submodule (own repo `OASIS-API-Core`). The save path, `HolonBase`, `HolonSavePlan` and the manager are in it, so the change spans three repos: Core, OASIS2 (Mongo provider, ONODE API, DNA), OPORTAL-JS. The Core commit that `dna/load-balancing-off` pins (`f469dea`) is a local commit (not on the remote), so Core work goes on a new local Core branch from it and the OASIS2 pointer is bumped to it. Pushing Core needs David's say-so (see questions).
- OPORTAL: the Security tab exists (`assets/components/modals/settings.html`), but its two-step sign-in is only a "Coming Soon" button (MFA is backend-only: `AvatarMfaController`). There is no avatar-level read-access-log toggle: the access log is only a per-app tri-state in the app-owner usage view (`assets/js/usage-charts.js`, `app-owner/{appId}/settings`). So there is no avatar setting to copy; I copy the backend pattern of `AvatarMfaController` + `MongoMfaStore`, and the UI pattern of the Preferences `settings-toggle`.
- Mongo stores one document per holon: the current version plus an embedded archive of earlier versions (`OasisHolonRevisionArchive`, each entry with a plain, unkeyed SHA-256). The save is a compare-and-swap (`MongoNativeRecordWriter.SaveAsync`, `ReplaceOne` against the exact observed BSON), so two simultaneous saves cannot both win; the loser gets a conflict.
- Today a second save that arrives with the same version number as the one just written is not rejected by Mongo (only moving backwards is). For sealed saves I add a stricter check (see 4).

## 2. What is sealed

Per holon version, when sealing is on for that save:

```
VersionSeal = HMAC-SHA256(key, PreviousVersionSeal || 0x1F || canonical(version))
```

- `canonical(version)`: Id, Version, VersionId, PreviousVersionId, HolonType, Name, Description, ParentHolonId, IsActive, Created/Modified/Deleted dates and avatar ids, and MetaData (keys sorted, values serialised with fixed rules, dates ISO-8601 UTC). Excluded: the seals, provider storage keys and revision ids, replica/provider metadata, children and navigation properties (they differ per provider or are separate holons).
- New optional fields on the holon version: `VersionSeal`, `PreviousVersionSeal` (strings, hex), plus `VersionSealKeyId` (which key signed it, so keys can be rotated). Old versions have none and read as "unsealed". No backfill, ever.
- The first sealed version has an empty `PreviousVersionSeal`. If sealing is turned off and later on again, the first sealed save after the gap starts a new segment (empty previous seal) and verify reports the gap as unsealed versions between two sealed segments.
- Key: HMAC key = HKDF of a server secret in environment variable `OASIS_HOLON_SEAL_SECRET` (name configurable in DNA). Never in DNA values, never in the database. Key ids `k1`, `k2`...: verify accepts every configured key id so a rotation does not break old chains. No secret configured = feature unavailable: saves proceed unsealed, verify says "unavailable".

## 3. The two switches and how they combine

- Node master switch (DNA `OASIS.HolonSeal.Enabled`, default false). False = the whole feature is dormant, save path identical to today, switches are stored but ignored.
- Per avatar (default off): the holon's owner avatar (its `CreatedByAvatarId`) turns it on/off in OPORTAL > Settings > Security ("Seal my data history"). Stored in a small Mongo collection keyed by avatar id (same pattern as `MongoMfaStore`), changes audited.
- Per app plan (default off): `AppUsageOverrides.SealedHistoryEnabled` (bool?), set by the app's owner/creator/developer through the existing `POST api/subscription/app-owner/{appId}/settings` (same `RequireOwnerAsync` rule: listed owners or an administrator), shown in the app-owner view next to the access-log choice. Audited like the other overrides.
- Combination: **a save is sealed if the owner avatar's switch is on OR the request's app's switch is on (and the master switch is on).** Either party can add protection; neither can lower the other's. Decision recorded per version only by the presence of a seal. An app that needs a guarantee for all its users turns its own switch on; a person who wants it for their own data in any app turns theirs on.
- Turning a switch off is honoured immediately and never rewrites anything: later versions are unsealed, earlier seals remain and still verify.

## 4. Save path (Core + Mongo), kept at zero cost when off

1. Core: static `HolonSealing` with `IHolonSealPolicy` (null by default => first line returns, no allocation) and the canonicalise/seal/verify functions (pure, unit tested). ONODE registers the policy; it answers from in-memory caches refreshed periodically (same approach as `AccessLogOverrides`), never a database call per save.
2. Manager (`PrepareHolonValuesForSaving` / save plan): asks the policy `ShouldSeal(ownerAvatarId, appId)`; sets a non-persisted request flag on the holon. `HolonSavePlan.StoreOwned` gets the new field names so a reload after save shows the stored seal.
3. Mongo writer (`MongoNativeRecordWriter.SaveAsync`, next to `MongoNativeHolonHistory.Stage`): when the flag is set, inside the same compare-and-swap, takes `PreviousVersionSeal` from the exact observed document (never from the caller), requires `holon.Version == observed.Version + 1` (else a conflict error and the caller retries; this is what stops two saves forking the chain), computes `VersionSeal`, writes both fields with the replacement. New versions' archived snapshots therefore carry their seals byte for byte.
4. Soft delete = a tombstone save, so it goes through the same path and is sealed. Hard delete (creator or Delete grant) removes the document and the chain: it cannot be proven by seals and is stated as not covered.
5. Replication/HyperDrive: replicas copy the holon with its seal fields as they are; they never recompute. Verify can be run against any provider that stores the fields. Providers that do not carry the fields read the versions as unsealed/unavailable, never wrongly "verified".

## 5. Verify

- `GET api/data/holon-seal/verify/{id}` (authorized exactly like the audit trail: caller must be able to read the holon). Walks versions from the latest down via `PreviousVersionId` / version number and returns: `verified` (every sealed version checks and the chain is unbroken), `broken` (with `brokenAtVersion`: seal does not match content, or previous seal does not match the previous version's seal, or a version in the middle is missing), `unsealed` (no sealed versions), `partial` (sealed from version N; earlier or gap versions unsealed), `unavailable` (no secret configured, or the provider does not carry the fields).
- The audit-trail response gets a top-level `Seal` summary (same fields) and each entry a `SealStatus` (`sealed` / `unsealed` / `broken`); existing fields unchanged, so PIPER's `admin_holon_history.js` keeps working and can show the status.
- OPORTAL: a "Sealed history" status in the holon history view and the toggles above.

## 6. What it protects, and what it does not (to be written up honestly)

Protects: editing a stored version's content or its `PreviousVersionId`, inserting a forged version, removing or reordering a version from the middle, swapping seals between holons or versions (the id and version are inside the hash), by anyone who has database access but not the secret.

Does not catch: removal of only the newest version(s) (the surviving chain is still valid; I mitigate by also storing the latest seal's version number in the owner-visible verify output, but only an external record of the head seal truly detects it); someone who has both database access and the secret (can recompute every seal); changes made before sealing was turned on (not backfilled on purpose); hard deletion of a whole holon; versions saved while sealing was off; and anything outside the holon itself (files, other holons).

## 7. Files to touch (planned)

Core (`OASIS-API-Core` submodule):
- `Holons/HolonBase.cs` (+ `Interfaces/Holons/IHolonBase.cs`): `VersionSeal`, `PreviousVersionSeal`, `VersionSealKeyId`.
- new `Holons/HolonSealing.cs` (policy interface, canonical form, seal, chain verify, result types).
- `Managers/HolonManager/HolonManager-Private.Helpers.cs` (request flag), `HolonSavePlan.cs` (StoreOwned list), `Helpers/Mapper.cs` (copy new fields).
- `Managers/OASIS HyperDrive/Synchronization/SyncContracts.cs` (carry fields in replication).
- Core unit tests: sealing, verify, tamper cases, switch matrix, unsealed old versions.

OASIS2:
- Mongo (`Providers/Storage/...MongoOASIS`): `Entities/HolonBase.cs`, `Helpers/DataHelper.cs` (the ~10 mapper spots that copy `PreviousVersionId`), `MongoNativeRecordWriter.cs`, `MongoNativeHolonHistory.cs` (seals survive archive; verify reads archive), `HolonRepository.Replica.cs`/`.Import.cs`.
- Other storage providers that serialise holon fields individually and need the three fields mapped (list confirmed during build; JSON-snapshot style providers such as the shared KeyValueStorage family carry them without code changes): SQLLiteDB, EdgeSQLite, Neo4j(+Aura), OracleDB, PostgreSQL, BigQuery, LocalFile. Any provider not updated reads as "unavailable" and is listed in the write-up.
- ONODE WebAPI: `Controllers/DataController.AuditTrail.cs` (+ new `DataController.Seal.cs`), `Models/Data` (response types), `Services/Subscription/AppAccounts.cs` (`SealedHistoryEnabled`), `Controllers/SubscriptionOwnerController.cs` + `MongoSubscriptionUsageRepository*.cs` (`SetAppOverridesAsync`), new `Controllers/AvatarSealController.cs` + `Services/Seal/*` (store, policy, key provider), `Startup.cs` registration. ONODE unit tests.
- DNA: C# class `OASISDNA` gets `HolonSeal { Enabled=false; SecretEnvVar="OASIS_HOLON_SEAL_SECRET"; KeyId="k1"; }` with typed defaults; entry in EVERY `OASIS_DNA*.json` copy (Default, Development, SYSTEM, test harness copies), the STAR ODK template (separate submodule) and the Railway `OASIS_DNA_JSON` variable (I will give David the exact key/values unless I am given Railway access); each key documented. Railway also needs the secret variable `OASIS_HOLON_SEAL_SECRET` (David sets; I never see it).
- Docs: `Docs/Devs/...` write-up (what it protects, what it does not, how to turn on), Postman/API docs entries.

OPORTAL-JS (`dev`): `assets/components/modals/settings.html` (Security toggle), JS for it (new small file or the settings script), `assets/js/usage-charts.js` (app-owner toggle), history view status, generated endpoint list.

## 8. Test plan

Unit: seal determinism; HMAC changes with any field; verify = verified; tamper by changing content / inserting / removing in the middle / reordering / swapping seals between holons; head-removal documented as undetected; old unsealed versions; unsealed gap; wrong or missing secret; key rotation; switch matrix (master off, avatar on only, app on only, both, neither, switch turned off mid-chain); same-version concurrent save rejected on the sealed path and untouched with seals off (byte-identical save result vs today). Mongo: run against a disposable local Mongo copy, never production. Everything created for tests (databases, containers, scratch files) is removed afterwards.

## 9. Questions for David (answers needed before I touch the save path)

1. OK to build on `dna/load-balancing-off` (where the audit-trail endpoint lives) and to create a new Core branch from the pinned `f469dea`? Pushing Core and OASIS2 branches: push to a feature branch for review, not to a deployed branch, unless you say otherwise.
2. Combination rule: OR (either switch seals; neither can lower the other). Agree?
3. Avatar switch scope: the holon OWNER's setting (data owner decides) rather than whoever clicked save. Agree?
4. Secret: a new Railway variable `OASIS_HOLON_SEAL_SECRET` that you set (never in DNA or the database). Agree?
