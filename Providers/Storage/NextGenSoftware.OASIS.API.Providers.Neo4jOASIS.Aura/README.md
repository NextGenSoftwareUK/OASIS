# Neo4j Aura compatibility provider

This project preserves the public `NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Aura.Neo4jOASIS(host, username, password)` entry point and delegates storage, network operations, driver ownership and transport-failure classification to the canonical Neo4j provider. It uses that provider's maintained source driver rather than a separate Neo4j.Driver4.x implementation.

Its OASIS provider identity remains `Neo4jOASIS`; this is an alternate constructor namespace, not a second independent HyperDrive provider identity. The package ID is `NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Aura`, preventing the previous collision with the canonical package. No package publication is implied by this source change.

## Connection

Pass the configured Neo4j connection URI, username and protected password to the existing three-argument constructor. Use the Aura-issued secure URI for the managed service and the appropriate trust configuration described by [Neo4j's driver documentation](https://neo4j.com/docs/dotnet-manual/current/connect/). Keep credentials in the host's protected configuration.

## Migration from the duplicated implementation

The old Aura source copied the storage implementation and exposed an independently replaceable public `Driver` property. Driver lifecycle now belongs to the canonical provider; configure connections through the constructor. The previous `IOASISSuperStar` declaration and `NativeCodeGenesis` method reported success without generating code and are removed. Use STAR's actual generation capability instead. Storage and network interfaces are inherited from the canonical provider.

Existing Aura data, old incomplete graph shapes and external consumers of the removed driver setter require their own migration/compatibility review. This change does not rewrite any deployed graph or promote source to production. The existing hosted-Aura account action remains separate.

## Acceptance scope

The new native suite targets this actual compatibility constructor on an official isolated Neo4j server, with26sync+26async checks, provider-key round trips and independent owned graph cleanup. Actual native acceptance passed in [CI46202018213](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46202018213):26sync+26asyncplus2provider-key modes, independent zero application data/relationships and exactly one validated required schema marker, followed by owned runtime/volume/build/cache cleanup. Hosted Aura routing, TLS/IAM, retained data and broader interface acceptance are separate.

The canonical provider requires one validated migration admission schema marker. Native cleanup acceptance excludes no unknown state: only that exact marker may remain; application/version nodes and relationships must be absent. The owned CI volume, including the marker, is removed on teardown.
