# Load-all on hosted request paths: plan (24 December 2026)

For scheduling after Friday's release. Core's load-all defaults stay as they are: about 114 provider classes rely on them. The
work below limits or pages the callers. MongoDB, PostgreSQL, Neo4j and SQLite already answer the identity and metadata
lookups in the database, so priority 1 bites on the other providers.

Found by reading the callers. No collection sizes or timings were measured.

## Priority 1: anonymous requests

The default token and public-key lookups in `IOASISStorageProvider` load every avatar and pick one.

| Request | Lookup |
|---|---|
| Reset password / validate reset token | `LoadAvatarByResetToken` |
| Verify email | `LoadAvatarByVerificationToken` |
| Refresh session token | `LoadAvatarByRefreshToken` |
| Sign in with a public key | `LoadAvatarByPublicKey` |

Proposal: paging does not help a lookup of one record. Give each a holon query on the token hash or key (the shared
key-value base and each native provider), one provider family at a time. Until a provider has it, rate-limit these routes.

## Priority 2: any signed-in caller

| Caller | Loads | Proposal |
|---|---|---|
| `DataController.Load` `load-all-holons` (all routes), `DataGrpcService`, GraphQL `Query` holons | Every holon of a type, then filters to what the caller may see | Require `limit` (default 100, maximum 500) and `offset` or a cursor; pass owner and public filters to the provider |
| `NFTManager.BurnSend` load-all NFT and GeoNFT reads | All Web3/Web4 NFTs with children | Page; load children only for the returned page |
| `NFTManager.Wallets` collection reads | All collections | Query by owner |
| `OLANDManager` | All OLAND holons | Page; query by owner or parcel |
| `ClanManager` (two reads) | All clans, then finds one or a member's | Query by id or member metadata |
| `STARNETManagerBase.Create.Load`, `COSMICManagerBase` | All STARNET holons of a type with children | Page the store listings; `loadChildren` false |

## Priority 3: Wizard only

| Caller | Proposal |
|---|---|
| `get-all-avatars`, `get-all-avatar-details`, GraphQL and gRPC equivalents | Page with the same `limit` and `offset` |
| `ShareController` share index backfill | Run in batches as a background job |

## Not request paths

`SandboxCleanupHostedService` (a background job over the sandbox database) and `Holon.Part1` / `GlobalHolonData`, whose
hosted callers were not traced; trace them before changing them.

## Order

1. Priority 1 lookups for the providers that serve hosted traffic.
2. A `limit`/cursor on the holon and avatar list contracts (REST, gRPC, GraphQL, SDKs, MCP tools, Postman and docs
   together), with today's behaviour kept only until the clients send it.
3. The manager reads in priority 2.
