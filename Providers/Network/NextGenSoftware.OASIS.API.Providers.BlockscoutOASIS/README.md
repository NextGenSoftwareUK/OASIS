# BlockscoutOASIS

Blockscout - open-source blockchain explorer and indexer.

Part of the [OASIS HOT-Swappable Provider Architecture](https://oasisomniverse.one).

## Usage

Read-only. Blockscout's PRO API needs an API key on every tier, including the free one
(https://docs.blockscout.com/devs/pro-api-responses-and-routes). Sign in at https://dev.blockscout.com to create one
(keys start `proapi_`; the free plan has a daily credit allowance).

`OASIS_DNA.json`, under `OASIS.StorageProviders`:

```json
"BlockscoutOASIS": {
  "BaseUrl": "https://api.blockscout.com/1/api/v2",
  "ApiKey": ""
}
```

- `BaseUrl`: REST v2 base URL. The number after the host is the chain id (1 is Ethereum mainnet).
- `ApiKey`: your key (secret). Required for `api.blockscout.com`; it is sent as `Authorization: Bearer`, never in the URL.

In code: `new BlockscoutOASIS(baseUrl, apiKey)`. The WEB4 CQL public source (`CQL_BLOCKSCOUT_PUBLIC_SOURCE_JSON`) takes its
key from the DNA setting, sends it only to `api.blockscout.com`, and its `apiUrl` is then `https://api.blockscout.com/1/api/v2/`.
The native transaction reader uses the caller's own connection (`endpoint` such as `https://api.blockscout.com/1/`, plus
`apiKey`); the server's key is never used for it.

Without a key, or when Blockscout refuses a request, operations return an `OASISResult` error that says what to set.

## Links

- [OASIS Website](https://oasisomniverse.one)
- [GitHub](https://github.com/NextGenSoftwareUK/OASIS)
- [NuGet](https://www.nuget.org/packages/NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS/)
