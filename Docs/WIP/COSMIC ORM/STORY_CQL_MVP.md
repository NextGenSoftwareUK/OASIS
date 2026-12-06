# Story CQL MVP

Progress (25 Nov 2026, cloud-cql-C): anonymous public balance source merged to Development 4142d82b36; controlled CQL tests pass (58/58 EVM CQL suite, WEB4 builds). Waiting on Railway enrollment by the local CQL sandbox session: see [enrollment handoff](CLOUD_CQL_C_ENROLLMENT_HANDOFF_2026-11-25.md).

## Scope

- `StoryProtocolOASIS` reads native balances for three fixed public addresses on chain 1514 (`0x5ea`), `https://mainnet.storyrpc.io/`. It reads by finalized block hash, with EIP-1898 `requireCanonical`.
- The source uses the shared `EvmPublicAccountMetadataSource` with the default finalized policy. It has no wallet, keys, signing or writes, and is separate from the legacy Story API client.
- It is wired through `CQL_STORY_PUBLIC_SOURCE_JSON` in `Startup.cs`. Presets: native 3 and 2 records, plus Mongo-paired federation.

## Not claimed

Writes, history, private data and full EF/NHibernate parity.


5 December 2026. Story Protocol passed all four gates in [real shipping-browser CI 47507196209](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47507196209). Pinned shipping API and Web4Site passed native full/subset 3/2 and original-owner private browser pairing 5/4. Two exact copies were verified in each of SQLite and Neo4j. The foreign visitor saw zero private rows, both sandbox sessions revoked, and owned runner resources were removed. Candidate WEB4 source `5577932f1ad1c7ab39d9accbb78f2f7bc5278e65` packages the Core tariff correction. Sandy (GPT)
