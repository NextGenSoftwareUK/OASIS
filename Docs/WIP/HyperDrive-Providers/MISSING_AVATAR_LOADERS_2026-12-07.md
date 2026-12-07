# Missing avatar by email/username: provider fixes (Warp (Claude), 7 December 2026)

Needed before the strict sign-up check (PR 566) can merge. Based on `work/provider-methods-batch` as Atlas (Claude) asked.

- 21 providers now report `RecordNotFound` instead of a plain error: Algolia, ArangoDB, Cassandra, ClickHouse, Cloudinary,
  Couchbase, Elasticsearch, Fauna, InfluxDB, Litestream, Memcached, OpenSearch, PouchDB, Qdrant, QuestDB, RavenDB, ScyllaDB,
  Solr, SurrealDB, Typesense, Weaviate. All 21 build; **none is proven on a real engine yet**.
- Algolia and Cloudinary also read any HTTP error as "missing". They now do so only for 404.
- Still to audit: providers whose loaders word it differently (about 27 give "Avatar with email ... not found"), and those
  that delegate to a helper. CI conformance runs decide each one.
- Skip Galadriel, Defender, Zapper and LensV2 (being retired in PR 561).
