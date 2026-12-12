# Fastly KV native (local-runtime scoped) — 30 November 2026

Branch `work/cloud-hd-fastly`, based on Development `0fe4f55e9`. No Fastly account was used, and no request went to api.fastly.com.

## Root cause and design

FastlyOASIS only used the Fastly management REST API (`api.fastly.com/resources/stores/kv/...`). That API is hosted-only. Fastly ships no local server for it, so the provider had no real backend it could be tested against without an account. Faking that API locally would only test a mock.

Fastly's official local runtime is **Viceroy**. It runs Compute Wasm packages and implements the KV Store and Secret Store hostcalls locally from `fastly.toml` `[local_server.*]`. Edge code reaches Fastly KV through the Compute KV Store API, so the design that is both real and deployable is:

- `ComputeService/` (in the provider folder) is a small Compute app on `@fastly/js-compute` 4.4.1, pinned by package-lock (integrity `sha512-gHecqdvN…uGufw==`). It reads and writes KV store `oasis_kv` through `fastly:kv-store` and exposes GET/PUT/DELETE `kv?key=`, `keys?prefix=&cursor=` (Fastly list paging, 1000 keys per page) and `health`.
- Every request needs a bearer token. The app compares it in constant time with secret `service_token` in secret store `oasis_secrets`.
- On Fastly, the same Wasm package runs with a linked KV store and secret store. Locally it runs on Viceroy.
- New explicit constructor `FastlyOASIS(Uri computeServiceUrl, string serviceToken)` uses `FastlyComputeKvBackend`. The URL must be https, or http on a loopback address.
- The hosted constructor `FastlyOASIS(apiToken, storeId)` (management API) is unchanged. Neither path falls back to the other: the caller's configuration picks one.

Two runtime facts were found and handled at their source, with no silent catch:

1. The KV delete hostcall reports NotFound for an absent key. The app answers 404 only after a read confirms the key is absent, and re-throws every other failure. The backend treats 404 on delete as success, as the management-API backend already did.
2. The KV list hostcall rejects an empty prefix. An empty prefix means every key, so the app sends an unfiltered listing.

The backend also rejects malformed key pages and repeated cursors.

## Evidence (local)

- Viceroy 0.22.0, built with `cargo install viceroy --version 0.22.0 --locked` from crates.io. The GitHub release download is blocked by this sandbox's proxy, but not on CI.
- The fixture `TestProjects/…FastlyOASIS.IntegrationTests/fixture/start-viceroy.sh` starts one Viceroy process per mode, each with its own empty in-memory KV store. The token file stays inside the `oasis-native.*` fixture.
- `FastlyNativeStorageConformanceTests`: async 26/26 and sync 26/26, `Succeeded` and `FixtureCleanupComplete` both true. An independent unfiltered listing found 0 keys in both stores afterwards.
- The rendered CI run script passed `bash -n`. It was also executed end to end locally: exit 0, fixture removed, no Viceroy process left.
- KV list paging was checked against Viceroy with 1,005 keys: a page of 1,000 keys with a cursor, then a page of 5 keys with a null cursor.
- Unit tests: 4 new `FastlyComputeProtocolTests` plus the 3 existing `FastlyProtocolTests` pass.
- CI entry: matrix `Fastly` in `.github/workflows/popular-providers-native-storage.yml`.

## Limits (what this does not prove)

- It does not test Fastly's managed KV service. That means no eventual consistency or replication across POPs, no real authentication or token scopes, no rate limits, no durability, and no deployment of the Compute service to Fastly. Managed-service acceptance stays a separate open gate (ACTIONS-FOR-DAVID: an empty CI KV store and token).
- The management-API constructor is still covered only by protocol tests.
- Viceroy KV is in memory, so these runs make no durability or restart claim.
