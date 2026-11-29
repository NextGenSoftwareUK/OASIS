# NetlifyBlobsOASIS

Stores avatars, avatar details and holons through Netlify Blobs using the shared OASIS record, graph, index and version policy. This adapter serializes stored records with the shared codec; callers must apply their required record encryption policy. It does not itself wrap records in a private encrypted backend.

## API transport

The public constructor takes siteId, accessToken, optional storeName (oasis) and optional apiUrl (https://api.netlify.com). Use a token from the deployment secret store. Reads/writes obtain signed URLs; API listings and deletes are direct. API credentials are never forwarded to signed URLs. No API failure changes transports.

## Runtime transport

FromRuntime(siteId, runtimeToken, uncachedEdgeUrl, storeName) selects the official runtime protocol explicitly. Supply the uncached edge origin and runtime token provided by Netlify's runtime environment. The uncached endpoint is required for strong reads; a cached edge origin is not interchangeable. Do not pass an API token or derive an uncached endpoint by rewriting an API hostname. Absolute HTTPS origins are required; HTTP loopback is supported for an isolated first-party development server.

The provider sends authenticated runtime requests directly using the same site/store/key layout as the API transport. It does not switch transports on failure, filter an unscoped listing in memory or patch the service. Dispose the provider after use to close its owned HTTP clients. Deactivation marks the provider inactive; final disposal ends the client lifetime.

## Verification boundaries

The original API-mode native run failed prefix-isolated parent queries in the official development server; the pinned server reconstructs API URLs without incoming query parameters. That is an open API-transport qualification issue. The explicit runtime path passes26sync+26async core-storage-v2 checks and2provider-key modes on the unmodified official @netlify/blobs11.1.12 BlobsServer in CI46238679086, with independently empty native files and all owned cleanup. This is a development runtime baseline; API-prefix qualification and managed global consistency, IAM, durability and deployment acceptance remain open.

[Official runtime/API request selection](https://github.com/netlify/primitives/blob/9aaef511171ed36ef22e802f51baec04b5f9e143/packages/blobs/src/client.ts). [Scoped qualification status](../../../Docs/WIP/HyperDrive-Providers/NETLIFY_RUNTIME_TRANSPORT_2026-11-29.md).
