# Vendored libraries

Third-party source kept in this repository, and why. Use the upstream NuGet package unless a row says a patch is needed;
record every new copy here (audit 2026-12-23, QUAL-6).

| Path | Upstream | Why it is vendored | Used by |
|---|---|---|---|
| `Providers/Storage/Neo4j.Driver.OASIS` | Neo4j .NET driver 4.3.2 (`UPSTREAM.json`) | Patch: connection-creation and cancellation ownership, built under the signed driver's public identity (its `README.md`, `PATCH.json`) | Neo4j providers |
| `External Libs/net-ipfs-core-0.55.0` | net-ipfs-core 0.55.0 | The shipping IPFS encoding ABI needs this pinned source; referenced through `External Libs/IpfsSdk.AppReferences.props` so apps do not resolve the obsolete package | IPFS provider and apps that compose it |
| `External Libs/net-ipfs-http-client-master` | net-ipfs-http-client | Same pinned SDK; also propagates text-read transport failures | IPFS provider and apps that compose it |
| `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.EOSIOOASIS/EOSNewYork.EOSCore` | EOSNewYork EOSCore | EOSIO client types, moved to .NET 10; the sources are compiled directly into the provider | EOSIO provider |
| `External Libs/Spectre.Console` | Spectre.Console | No reason recorded and no project outside its own folder references it (only `The OASIS.sln` lists it). Candidate for removal in favour of the NuGet package | Nothing |
