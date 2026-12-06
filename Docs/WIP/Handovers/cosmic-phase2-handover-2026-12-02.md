# COSMIC phase 2 / extensions handover (2026-12-02 ~11:00 UTC, COSMIC takeover session)

Worktree C:/Source/wt-gap2 (branch work/cosmic-gap2). Push to Development as one batch at most every 30 min; docs also to master (checkout files onto origin/master in a temp worktree, push). No Claude attribution. Clean bin/obj after builds.

## State
- Parity 168/168. Extensions 9/13: X07 is red only for the cloud KMS protector (David's account; WEB4 env composition plus two-container CI 46846617195 done). X10, X10a and X10b need hosted acceptance; David must approve test avatars directly in the doing session (ACTIONS-FOR-DAVID).
- Track 3 native CQL CI-verified: 57/248 (as of 14:40; Aptos green too) (list in Docs/WIP/COSMIC ORM/PHASE2_PROVIDER_MATRIX.md). Source: CQL 133/248, import 41/248, general virtual mapping 3/248.
- Track 9 sandbox 62/226; hosted checks blocked on the same approval.
- New workflows (recipe: copy nats-native-cql.yml, replace the fixture step; seed run, restart, reuse run, assert TRX 1/1): pocketbase, supabase, firebase, embedded (DuckDB+LocalFile), s3 (MinIO), ethereum (anvil, mnemonic gives the fixture key), nats, cassandra, cockroach, chroma, azureblob (Azurite), clickhouse (HTTPS + test CA), all green.
- ethereum-native-cql.yml is now a 12-chain EVM matrix. Ethereum is green. The other 11 chains needed the compiled Web3Core artifact (now compiled with solc 0.8.26 in the workflow) and OASIS_WEB3CORE_STORAGE_ENCRYPTION_KEY (added; rerun from the 13:21 push). If they still fail, read `gh run view <id> --log-failed | grep -v warning | grep -A3 "Error Message"`.

## Next queue
1. Check the EVM matrix result; update counts in MASTER_ROADMAP, matrix and work log.
2. 142 CQL test classes are not named by any workflow (some run via broad filters; check each). Native quick wins with Docker: ElasticsearchCqlNativeTests, the EVM chains (Arbitrum/Avalanche/Base/BNB/Fantom...CqlNativeTests on anvil, reuse ethereum workflow).
3. 46-provider gap queue in the matrix doc (no workflow at all); cloud-only ones need accounts (ACTIONS-FOR-DAVID).
4. Track 4: general virtual mapping beyond Mongo/SQLite/Neo4j.
Work log: Docs/WIP/COSMIC ORM/GPT_COSMIC_TAKEOVER_WORK_LOG_2026-12-01.md.

Push tip: someone else may push at the same moment. Retry the fetch, rebase and push up to 3 times. Docs go to master by checking the files out onto origin/master in a temp worktree.

## Update 16:10 UTC
- Native CQL 58/248. Green since the last update: Aptos (local testnet), Meilisearch 1.56.0 over TLS. Meilisearch's test was stale: since 4c3d1016 the provider adds settings tasks, and the test now counts tasks by type.
- In flight, pushed 16:29: memcached-native-cql.yml, now one phase on a fresh server; the test admits one volatile generation per run, and the workflow writes demo-seed.json and active-generation.pending.json the way run-cosmic-memcached-linux.py does. influxdb-native-cql.yml (2.7 over TLS, environment.json holds bucketId/orgId) is on its first run, 46921701389.
- Remaining native classes no workflow runs: Garnet (complex fixture-admission files; read run-cosmic-garnet script first), IPFS (needs Kubo plus a Mongo root), NEAR, Polkadot, SOLID, Sui (local nodes), Upstash (wait for the provider-completeness session's KeyValueStorageProviderBase restore, local_df964765).
- Then the 46-provider gap list (matrix doc), then track 4 (virtual mapping beyond Mongo, SQLite and Neo4j).
- Garnet: the test depends on the generation-2 fixture-admission lifecycle (Scripts/TestHosts/admit-cosmic-garnet-demo-generation.py, garnet_fixture_lifecycle.py: garnet.conf, admitted-seed.json, store.json, fixture-admission.json, checkpoint dir). Port that admission into a workflow step before counting Garnet. It is a bigger job than the other providers.
- 17:00 push: Memcached green (59/248). InfluxDB fix (optional parent_holon_id in the snapshot) rerunning.
- Sui: reuse the localnet and publish steps from sui-native-storage.yml (sui start on port 9000, deployment.json). SuiCqlNativeTests also needs OASIS_SUI_CQL_DEPLOYMENT (that deployment.json) and OASIS_SUI_CQL_STATE/demo-deployment.json with sourceKind "dedicated-cosmic-cql" and a second storageObjectId (create a second storage object through the package). Bigger than the Docker ones.
- InfluxDB green (46933819484). Native CQL 60/248 at 17:40.

## Paused 2026-12-02 ~18:15 UTC (David at 80% weekly usage)
- Everything pushed. Native CQL 60/248 on Development and master (MASTER_ROADMAP track 3). The wt-gap2 worktree and branch are removed. To resume, create a new worktree from origin/Development and start at item 1 of the queue (Garnet).
