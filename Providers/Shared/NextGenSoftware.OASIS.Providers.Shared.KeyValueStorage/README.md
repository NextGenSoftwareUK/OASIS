# NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage

Complete OASIS storage provider implementation (avatars, avatar details, holons, parent/child links, search, import/export) over any key-value or blob service. Used by the edge KV and blob storage providers. https://oasisomniverse.one

## Native NFT request ownership

`NftMintIntent.Capture(IMintWeb3NFTRequest)` returns an invocation-owned copy of the public request contract. Capture once before validation and the first await; use that copy for recipient lookup, metadata projection and signing. Metadata dictionaries (including comparer), tags and image/thumbnail bytes are copied; nulls and scalar defaults are preserved. The caller must not mutate during synchronous capture. The helper does not authorize spending, validate chain support, publish metadata or submit transactions. Cosmos and Sui mint cores use it; this is not automatic adoption by every provider. `NftMintIntentTests` enumerates inherited contract properties and checks nested mutation/null behavior.

## Installation

```sh
dotnet add package NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage
```

[NuGet versions](https://www.nuget.org/packages/NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage) · [Source project](https://github.com/NextGenSoftwareUK/OASIS/blob/Development/Providers/Shared/NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage/NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.csproj)

Choose a published version compatible with the other OASIS packages in your application. This guide describes current source; older packages may not contain the same functionality.

## Frameworks and dependencies

Declared target frameworks: `net10.0`.

Direct external package references:

- `NextGenSoftware.OASIS.API.Core`

Project references and conditional dependency versions are recorded in the source project. NuGet restore resolves packaged dependencies; do not mix arbitrary DLLs from different release graphs.

## Integration and configuration

Use this package for the responsibility described above, alongside its owning OASIS runtime/provider integration. Inspect the source project's public APIs and owning component documentation for construction and configuration; this package installation command does not start an API server, authenticate an avatar or provision an external service.

Provider adapters require their respective service configuration and credentials. Runtime libraries require the host application's lifecycle and persistent paths where applicable. Supply only the settings actually required by the owning component; do not copy production DNA into a client or public release.

## Secondary indexes

Filtered lookups read only matching records. Each save writes index keys next to the record:

| Key | Answers |
| --- | --- |
| `holon-parent/{parentId}/{holonId}` | child loads |
| `index-owner/{avatarId}/{holonId}` | export of one avatar's holons |
| `index-meta/{hash(key,value)}/{holonId}` | metadata lookups |
| `index-token/{kind}/{hash(token)}/{avatarId}` | verification, reset and refresh tokens, public and private keys |
| `index-type/{holonType}/{holonId}` | loading all holons of one type (untyped holons have no entry) |
| `index-history/{meta, type or parent}/.../{holonId}` | historical (`version > 0`) lookups of a value or parent the holon no longer has |
| `index-state/{holon-2 or avatar}` | marks an index as complete |

Names are hashed, so no metadata value, token or wallet key appears in a key.

- **When the index is built.** Activation builds it once for a store with no `index-state` marker (an empty store needs no build and is not written to). Lookups never write. This reads every record and writes one key per indexed value, so it takes time and, on metered or blockchain stores, costs money.
- **Before the marker exists** (records that could not be read) lookups read the collection, so that those records are reported. An instance that was never activated refuses filtered lookups.
- **Stores indexed by an earlier version** have no `holon-2` marker, so their next activation indexes every record again, including its archived versions.
- **Older writers.** An instance running an older version saves records without index keys. After every writer is upgraded, call `RebuildSecondaryIndexesAsync()`.
- **Historical versions** (`version > 0`) of child, metadata and type lookups read the current entries plus the history entries. History entries are written only when a value changes with version control on.
- **Read-only stores** report `IKeyValueBackend.IsReadOnly`, keep no index and read their whole collection.
- **Loading all** holons or avatars (or all untyped holons), search and visibility-scoped loads still read the collection.

## Errors and security

For APIs returning `OASISResult<T>`, check `IsError`, `ErrorCode` and `Message`; do not treat a failed result as success. Preserve useful diagnostics without logging access tokens, passwords or private keys. Keep secrets in the host's appropriate protected configuration or platform storage.

## Platform requirements

Target-framework compatibility is not proof that every native dependency or external service works on every operating system. Check the selected version's platform assets and native/service requirements before deployment. Unity/mobile integrations require their supported platform layer and packaging workflow; a managed NuGet archive alone does not establish Android/iOS, IL2CPP or two-device convergence acceptance.

## Troubleshooting

- Restore/assembly mismatch: pin a coherent set of package versions and inspect the dependency graph.
- Configuration or authentication error: inspect the owning component's result diagnostics and service requirements without exposing secrets.
- Native loading failure: verify OS/architecture and required native artifacts rather than suppressing the error.
- Missing functionality in an older version: compare the immutable released source and release notes, not only the moving Development branch.

## Releases and further documentation

[Verified release matrix](https://github.com/NextGenSoftwareUK/OASIS/blob/Development/Docs/WIP/Release and Status/OASIS_RELEASE_STATUS.md) · [Documentation audit](https://github.com/NextGenSoftwareUK/OASIS/blob/Development/Docs/WIP/Release and Status/RELEASE_DOCUMENTATION_AUDIT.md)

Published NuGet versions are immutable. Updated documentation ships with a new unpublished package version after checked promotion and publication. This metadata-backed guide does not replace product-specific API examples or claim unverified platform tests.

