# FastlyOASIS

Fastly - edge cloud platform for CDN streaming and compute.

Part of the [OASIS HOT-Swappable Provider Architecture](https://oasisomniverse.one).

## Usage

Register in your `OASIS_DNA.json`:

```json
{
  "DefaultProviders": ["FastlyOASIS"]
}
```

## Backends

- `new FastlyOASIS(apiToken, storeId)` — the Fastly KV management REST API (api.fastly.com).
- `new FastlyOASIS(new Uri(computeServiceUrl), serviceToken)` — the OASIS KV Compute service in `ComputeService/`,
  which uses the Compute KV Store API. Deploy it to Fastly with a KV store `oasis_kv` and a secret store
  `oasis_secrets` (secret `service_token`, 32+ chars) linked, or run it locally on Viceroy, Fastly's local runtime
  (`npm ci && npm run build`, then `viceroy serve -C <fastly.toml with [local_server] kv/secret stores> bin/main.wasm`;
  see `TestProjects/NextGenSoftware.OASIS.API.Providers.FastlyOASIS.IntegrationTests/fixture/start-viceroy.sh`).

## Links

- [OASIS Website](https://oasisomniverse.one)
- [GitHub](https://github.com/NextGenSoftwareUK/OASIS)
- [NuGet](https://www.nuget.org/packages/NextGenSoftware.OASIS.API.Providers.FastlyOASIS/)
