# DenoDeployOASIS

Deno Deploy - globally distributed serverless JavaScript runtime.

Part of the [OASIS HOT-Swappable Provider Architecture](https://oasisomniverse.one).

## Usage

Register in your `OASIS_DNA.json`:

```json
{
  "DefaultProviders": ["DenoDeployOASIS"]
}
```

## Links

- [OASIS Website](https://oasisomniverse.one)
- [GitHub](https://github.com/NextGenSoftwareUK/OASIS)
- [NuGet](https://www.nuget.org/packages/NextGenSoftware.OASIS.API.Providers.DenoDeployOASIS/)

## Native KV Connect acceptance

Official denokv0.14.0 passed26sync+26async core-storage-v2 checks plus provider-key round trips in both modes in [CI46198707620](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46198707620). Independent SQLite inspection after stopping the owned server found0KV rows, and owned runtime/volume/build/cache cleanup passed.

Use `new DenoDeployOASIS(accessToken, databaseId)` for the current [hosted v2 metadata URL](https://docs.deno.com/deploy/reference/deno_kv/), or `new DenoDeployOASIS(connectEndpoint, accessToken)` with a `Uri` for an explicit hosted/self-hosted [KV Connect endpoint](https://github.com/denoland/denokv/blob/0.14.0/proto/kv-connect.md). Both use the same native HTTP/protobuf backend. Metadata field selection follows negotiated protocol1(uuid) or2/3(databaseId); data URLs resolve against the final metadata request URL. Use HTTPS except for explicit loopback development. Tokens belong in protected environment configuration.

This is local native acceptance, not hosted-account/TLS, old retained-data, every interface or global HyperDrive certification. No hosted credential was used or stored in CI evidence.
