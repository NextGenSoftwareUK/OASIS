# Provider connections and avatar storage: work log

Branch `fix/provider-connections-and-avatar-storage` (parent repo and the API Core submodule). Security audit 3 (Claude).

Progress: 9/9 items committed (updated with each commit below).

| # | Item | State |
|---|---|---|
| 1 | Native-import readers connect to the address they checked (Core guard also treats NAT64 and 6to4 as non-public) | committed; red on old code, green; Oracle not done (see open items) |
| 2 | Neo4j native import accepts only `bolt` and `bolt+s`; `bolt+ssc` only for private development hosts | committed with item 1 (same reader file); red on old code, green |
| 3 | One avatar storage record for stores outside the OASIS databases; saving no longer changes the caller's avatar | committed; red on old code, green (Core 750/750 in the changed test classes) |
| 4 | SEEDS pay, donate, reward and invite sign with the sender's own key, and only for the authenticated sender | committed; red on old code (8/8 fail), green (9/9) |
| 5 | Chain providers (Aptos, TRON, Hedera, NEAR, Base) need their network named in DNA; NEAR request arguments cannot replace it | committed; red on old code (8 boot loader and 2 NEAR tests fail), green |
| 6 | Databricks binds values as statement parameters | committed; red on old code (3/3 fail), green |
| 7 | Mapbox escapes caller text and takes routing profiles from a fixed table | committed; red on old code (5/5 fail), green |
| 8 | Aztec CLI receives each value as one argument | committed; red on old code (2/2 fail), green |
| 9 | World ID loaders report not found; proofs are bound to the configured action and the caller | committed; red on old code (3/3 fail), green |

## Open items

- Oracle native import (item 1): done on 22 December 2026 (see the entry below).
- WEB6 outbound address checks: `McpHttpClient.IsSpecialPurpose` (WEB6 branch `fix/web6-agents-and-endpoints`) already refuses NAT64, 6to4, Teredo and the other special-purpose ranges; the Core guard refuses NAT64 and 6to4 here. Closed.
- Web3Core EVM providers still write the whole avatar, but through `EncryptedRecordCodec`, so no field is readable on
  chain. Left as is.
- Aztec: the provider still falls back from the Node.js service to the CLI when the service call fails. Kept; whether the
  fallback should stay is a product decision.
- World ID: the v2 verify API may expect `signal_hash` rather than `signal`. Not checked against a live World ID app.
  The action comes from the constructor or `WORLDID_ACTION`, like the existing `WORLDID_APP_ID` and `WORLDID_API_KEY`.
- `OASIS_DNA_SYSTEM.json` is encrypted, so its chain settings could not be checked.
- Pinned SQL Server connections use `HostNameInCertificate`; an Azure SQL gateway redirect to another host is not followed
  when pinned by address. MySqlConnector sends no SNI when the server is an address.
- Tests that need CI fixtures or tools fail locally by design and were not counted: native engine catalogue tests
  (`NativeEngineFixture`), tests that require `GITHUB_ACTIONS`, pinned fixture files (Databricks notebook, Mapbox style),
  the NEAR SDK bridge `node_modules`, and the Neon, Fly and Nile fixture databases.
- Docs (this log, `ACTIONS-FOR-DAVID.md`, `OASIS_DNA_Reference.md`) are committed on the branch only; they still need
  to reach `Development` and `master` when the branch is merged (no push from this batch).

## 2026-12-21

- Started the batch from `514c17b83d`. The earlier EOSIO/Telos signing commit was already in the base, so nothing was cherry-picked.
- Built all nine items and their tests. Every new test was run against the old code (sources switched back, test seams
  kept) through the shared build slot, and fails there; then against the fixed code, where it passes.
- DNA: every committed copy already sets the five chain blocks explicitly, so no JSON changed; `check_dna_key_sync.py`
  reports 22/22 copies match. Added an ACTIONS-FOR-DAVID entry (CHAIN-NETWORK-DNA-2026-12-21) with the Railway keys.

## 2026-12-22

- Items 1 and 2 committed: Core `876cdaa` (guard) and the parent commit with the readers, the vendored Neo4j driver hook
  and the tests. Full unit test runs of the eight reader projects and of the providers built on the changed PostgreSQL,
  S3 and Neo4j code (Neon, Fly, PgVector, Nile, Tigris, MinIO, Neo4j2, Aura) pass apart from the CI-fixture tests above.
  The run also showed that a DynamoDB endpoint that drops the connection raised an `IOException` out of the reader; it
  is now reported as a native import error like other transport failures.
- Item 4 committed: SEEDS pay, donate, reward and invite resolve the sender's Telos account and key from the sending avatar, only when it is the authenticated caller; the recipient's key is never used.
- Item 5 committed: Aptos, TRON, Hedera, NEAR and Base refuse to register, naming the missing DNA keys, instead of assuming mainnet; other providers still start. NEAR SDK arguments cannot replace the operation, endpoint, network or contract. DNA reference documents the keys; ACTIONS-FOR-DAVID lists the Railway keys to check.
- Item 6 committed: Databricks sends every caller value as a named STRING parameter of the Statement Execution API; lookups on any other field are refused.
- Item 7 committed: Mapbox builds every request through one helper that escapes each path segment and query value and takes routing profiles, geocoding endpoints and tile formats from fixed tables.
- Item 8 committed: the Aztec CLI service starts the CLI with ProcessStartInfo.ArgumentList, so each value reaches it as one argument.
- Item 9 committed: World ID avatar loaders return not found; VerifyProofAsync uses the configured action and the authenticated caller's avatar id as the signal, and sends nothing without them.
- 2026-12-22 Item 3 committed: AvatarManager gives a local store the caller's avatar and any other store a detached copy without wallet keys; Arbitrum, Avalanche, Base, EOSIO, Moralis, Telegram and PLAN write AvatarStorageRecord; unused whole-avatar helpers removed. Core refresh-credential tests now compare with the stored form; the V2 save helper test checks the store gets a keyless copy.

## 2026-12-22 - Oracle native import pinned (Sonnet session)

- The driver (Oracle.ManagedDataAccess 23.6) has no certificate callback, so the reader could not connect to an address it had checked and still verify the certificate by name; the driver resolved the name again at connect time.
- Fix: over `tcps` the reader resolves the host once with the Core guard (public addresses only) and connects to that address; the descriptor carries `SSL_SERVER_DN_MATCH=TRUE` and `SSL_SERVER_CERT_DN` set to a new required `serverCertDn` setting, so the certificate is checked against the expected subject instead of the address. A missing or malformed `serverCertDn` (anything outside letters, digits and `=,._ -`) is refused before any connection. `tcp` (private test hosts only) keeps the old name check.
- Tests: `OracleNativePinningTests` 7/7 (refusals, injection attempt in the DN, descriptor carries the pinned address, IPv6 in brackets). The real TLS handshake runs only against an Oracle TLS listener: the existing CI native-import workflow uses `tcp` on a private host, so no CI job exercises the `tcps` path yet; a `tcps` fixture is needed to prove the DN match.
- Surfaces changed: C# provider, `Docs/Devs/NATIVE_DATA_IMPORT.md`, `Native-Data-API.md`, the native-data Postman collection (`oracleServerCertDn` variable). Behaviour change for callers: every Oracle native connection over `tcps` must now send `serverCertDn`.
- Still open: World ID `signal_hash` (needs a live World ID app); product decisions (Web3Core whole-avatar storage, Aztec CLI fallback); 13 tests that need CI fixtures (Neon, Fly and Nile databases; EOSIO, World ID and NEAR engines; `GITHUB_ACTIONS`; Databricks and Mapbox fixture files; the NEAR bridge `node_modules`).
