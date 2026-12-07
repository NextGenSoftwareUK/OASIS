# Missing avatar by email/username: provider fixes (Warp (Claude), 7 December 2026)

Needed before the strict sign-up check (PR 566) can merge. Based on `work/provider-methods-batch` as Atlas (Claude) asked.

- 21 providers now report `RecordNotFound` instead of a plain error: Algolia, ArangoDB, Cassandra, ClickHouse, Cloudinary,
  Couchbase, Elasticsearch, Fauna, InfluxDB, Litestream, Memcached, OpenSearch, PouchDB, Qdrant, QuestDB, RavenDB, ScyllaDB,
  Solr, SurrealDB, Typesense, Weaviate. All 21 build; **none is proven on a real engine yet**.
- Algolia and Cloudinary also read any HTTP error as "missing". They now do so only for 404.
- Still to audit: providers whose loaders word it differently (about 27 give "Avatar with email ... not found"), and those
  that delegate to a helper. CI conformance runs decide each one.
- Skip Galadriel, Defender, Zapper and LensV2 (being retired in PR 561).

## Second pass: loaders worded differently (Warp (Claude), 7 December 2026)

Now report `RecordNotFound` for a missing avatar by email and username (13 providers):
Arbitrum, BigQuery, Databricks, Fantom (username only), Milvus, Optimism, Pinata, PlanetScale, Redshift, Snowflake,
Telegram, Xata, Zilliz.

Faults found on the way and fixed:

- Databricks: HTTP 200 with a `FAILED` or `PENDING` statement read as an empty result, and a failed write as success.
- LocalFile, Optimism, Fantom (username): a record that could not be read was skipped and the lookup said "no such avatar".
- Pinata: email and username were not URL-encoded, so an address containing `+` was searched for as a different one.

Deliberately **not** marked, because an empty answer from these does not prove the account is absent. Each stays a plain
error, so the strict sign-up check refuses rather than guesses if one is in the failover list:

| Provider | Why the lookup cannot say "absent" |
|---|---|
| Avalanche | Compares the contract's `AvatarId` with the email or username, and skips records it cannot read |
| Fantom (email) | Walks indexes `0` to `count - 1` and skips failures; the contract's first id is not confirmed |
| BNB Chain | `0x`, an RPC `error` object and an unparsable record all give the same message |
| Base | Calls an HTTP path on the RPC endpoint; an empty body proves nothing |
| Moralis | A refused contract call and an unconfigured contract both fall through to "not found" |

These five lookups need rewriting against their contracts before they can serve sign-up. None of this pass is proven on a
real engine yet.
