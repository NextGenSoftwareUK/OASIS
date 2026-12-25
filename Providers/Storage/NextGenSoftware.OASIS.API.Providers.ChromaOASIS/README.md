# NextGenSoftware.OASIS.API.Providers.ChromaOASIS

Chroma OASIS Provider - open-source embedding database for OASIS holons and avatars via Chroma REST API. https://oasisomniverse.one

## Installation

```sh
dotnet add package NextGenSoftware.OASIS.API.Providers.ChromaOASIS
```

[NuGet versions](https://www.nuget.org/packages/NextGenSoftware.OASIS.API.Providers.ChromaOASIS) · [Source project](https://github.com/NextGenSoftwareUK/OASIS/blob/Development/Providers/Storage/NextGenSoftware.OASIS.API.Providers.ChromaOASIS/NextGenSoftware.OASIS.API.Providers.ChromaOASIS.csproj)

Choose a published version compatible with the other OASIS packages in your application. This guide describes current source; older packages may not contain the same functionality.

## Frameworks and dependencies

Declared target frameworks: `net10.0`.

Direct external package references:

- `NextGenSoftware.OASIS.API.Core`

Project references and conditional dependency versions are recorded in the source project. NuGet restore resolves packaged dependencies; do not mix arbitrary DLLs from different release graphs.

## Integration and configuration

Use this package for the responsibility described above, alongside its owning OASIS runtime/provider integration. Inspect the source project's public APIs and owning component documentation for construction and configuration; this package installation command does not start an API server, authenticate an avatar or provision an external service.

Provider adapters require their respective service configuration and credentials. Runtime libraries require the host application's lifecycle and persistent paths where applicable. Supply only the settings actually required by the owning component; do not copy production DNA into a client or public release.

## Native CQL

Holon queries run as one Chroma `where` filter over the authorized catalogue (at most 100 holons): `Id`, `Name` and `Description` `==` / `!=`, `&&`, `||`, `!`, text, whole-number and boolean metadata `==` / `!=`, and paging ordered by identity. All comparisons are ordinal and case-sensitive. `Contains`, `StartsWith`, `EndsWith`, ordering and range comparisons are refused. Holons written before the content fields were added return `CQL_CONTENT_INDEX_INCOMPLETE` for content queries until they are saved again; identity queries still serve them. Do not run an older version of this provider against the same collection: its upserts leave the newer content fields unchanged, so content queries would answer from stale values.

Each holon record carries at most six metadata keys (`oasis_id`, `ParentHolonId`, `cql_state`, `cql_name`, `cql_description` and `cql_meta`, which holds all typed MetaData in one array), however many MetaData entries it has. [Chroma Cloud limits](https://docs.trychroma.com/cloud/quotas-limits) a record to 32 metadata keys of at most 36 bytes, a metadata value to 8,182 bytes and a query to 8 `where` predicates. On Chroma Cloud, a longer description cannot be saved, and a query with many comparisons fails with `CQL_QUERY_FAILED`. Self-hosted Chroma does not apply these quotas.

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

