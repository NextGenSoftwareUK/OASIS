# NextGenSoftware.OASIS.API.Providers.XataOASIS

Xata OASIS Provider: OASIS holons and avatars on a Xata PostgreSQL branch, with native CQL. https://oasisomniverse.one

## Installation

```sh
dotnet add package NextGenSoftware.OASIS.API.Providers.XataOASIS
```

[NuGet versions](https://www.nuget.org/packages/NextGenSoftware.OASIS.API.Providers.XataOASIS) · [Source project](https://github.com/NextGenSoftwareUK/OASIS/blob/Development/Providers/Storage/NextGenSoftware.OASIS.API.Providers.XataOASIS/NextGenSoftware.OASIS.API.Providers.XataOASIS.csproj)

Choose a published version compatible with the other OASIS packages in your application. This guide describes current source; older packages may not contain the same functionality.

## Frameworks and dependencies

Declared target frameworks: `net10.0`.

Direct external package references:

- `NextGenSoftware.OASIS.API.Core`

Project references and conditional dependency versions are recorded in the source project. NuGet restore resolves packaged dependencies; do not mix arbitrary DLLs from different release graphs.

## Integration and configuration

Construct the provider with the PostgreSQL connection string of one Xata branch, in Npgsql form:

```csharp
var provider = new XataOASIS("Host=<branch host>;Port=5432;Database=<database>;Username=<user>;Password=<password>;SSL Mode=VerifyFull");
await provider.ActivateProviderAsync();
```

Activation creates the `oasis_avatars`, `oasis_avatar_details` and `oasis_holons` tables when they are missing. Storage,
search and native CQL are the shared PostgreSQL-wire implementation used by PostgreSQLOASIS.

Breaking change: the old `XataOASIS(workspaceUrl, apiKey)` constructor used the Xata Lite REST data API, which was
[permanently retired on 28 February 2026](https://github.com/xataio/client-ts). Data is not migrated by this provider.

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

