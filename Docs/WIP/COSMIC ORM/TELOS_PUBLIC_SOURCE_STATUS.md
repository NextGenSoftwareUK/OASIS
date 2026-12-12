# Telos EVM public CQL candidate

1 November 2026. Native CQL/manager/commented C# and actualCLI3/2 are verified. HTTP admission, Mongo and hosted gates remain open. No hosted claim.

## Verified native contract

- Current official endpoint: `https://rpc.telos.net/`, mainnet chain40 (`0x28`). Telos documents the old `/evm` endpoints as legacy; this new representation does not change legacy provider code.
- Observed canonical genesis: `0x36fe7024b760365e3970b7b403e161811c1e626edd68460272fcdfa276272563`.
- Shipping .NET transport with Core NativeConnectionGuard and public-address checks succeeds. A finalized header and three balances bound to its hash using EIP1898 `requireCanonical:true` pass. No latest downgrade, endpoint switch, user-agent spoofing or guard bypass.
- One fixture balance is nonzero. Quantities remain hex in diagnostic evidence; the shared reader will map them to exact decimal strings. Finality is RPC-reported, not independent consensus verification.

## Preserved diagnostic history

Python urllib received HTTP403/error1010 before chain identity. That does not establish that the shipping reader cannot connect. The guarded .NET response returned HTTP200 and correct chain0x28, but the probe initially miscompared it because LoadIntoBufferAsync.GetResult emitted a VoidTaskResult object into the PowerShell pipeline.

Offline reproduction proved the root cause. The helper now suppresses that void result; its offline regression asserts exactly one string result and one recorded request. An explicit journalled continuation reused the captured chain response and continued with genesis/finalized/balance reads. It did not replay chain identity or overwrite either original failure.

## Native CQL and developer demo complete

Thin Telos descriptor over unchanged EvmPublicAccountMetadataSource binds ProviderType.TelosOASIS, chain0x28, pinned genesis, root path and TelosAccountAddress.18new controlled tests pass/0skips; wrong chain/genesis/header/envelope, partial/overflow data, precision, paging, cancellation, unsupported keys/scans/writes and credential configuration are covered. Existing green source network tests were not rerun; no shared algorithm change.

One actual published C# test passes3/2/0skips through HolonManager/LINQ. Actual --telos-public console3/2 also passes. Readable guide: Docs/Devs/TELOS_PUBLIC_ACCOUNT_CQL_GUIDE.md. Source-bound native-qualified ACK freezes the original catalogue. First consumer compile failed before tests because the provider had not been rebuilt; proper provider-before-consumer order fixed it. Original controls-build.log is preserved; corrected controls-fixed-build.log succeeds. No native request ran on the compile failure.

## HTTP and prepared-host milestone

Core1query-admission control, API2permission/preset/discovery controls and local HTTP1native test pass/0skips. Native3/2, Mongo5/4 and foreign-private0/public3 pass, with2SDK-owned saves and9query receipts. Exact marker/nonce-verified fixture database removed, original intent/saveACKs/cleanupACK preserved; owned Mongo stopped/27029absent. No fixture replay. Controlled auth/billing only; this is not hosted/production settlement/replica proof.

Publisher9pure controls and client1preparation/reuse control pass. Website task test9e286e4 pushed; published main remains9413da3. Actual protected candidate exported as public profiles/examples passes all4presets against shipping CQL compiler/Mongo capabilities:1test/0skips, no source activation/network/database. Three-setting/free4preset candidate prepared only; no live settings/deployment mutation. Source-bound native/local ACKs freeze catalogue/proofs. Core80b879b task ref pushed/ref-verified; parent manifest/gitlink advance together.

## Hosted acceptance complete — 1 November 2026

Code91bf543d and settingsad7aab39 succeeded at parent7c498e0f/Core80b879b. Native3/2, Mongo-paired5/4, repeat0new/2existing, foreign-private0/public3 and exact SQLite/Neo4j replicas2/2 pass. Two normal private saves/version1; no pending intents. All native rows retain chain40/finalized metadata and one hash per selection. Immutable completion ACK under HostedQueryAcceptance-TelosOASIS freezes this cohort; never replay/resave. Earlier pending-hosting statements are superseded. Counts47integrated/43hosted/browser5/open38.

Mongo demo records retain identity/name/description/provenance, not full native metadata; balances/block data remain native. This proves scoped query federation and replication of the demo records, not full state migration. Finality is RPC-reported, not independent consensus verification.

## Sandbox publication complete

Telos hosted HTTP acceptance is complete at parent7c498e0f2e8a97207fb8d511d35cea521e7e240c/Core80b879b0ef289ccfff3b7efefa5a9ff26e6b4135, settingsad7aab39 SUCCESS. Native3/2, paired5/4, reuse0new/2existing, private0/public3, replicas2/2 and two version1 saves/no pending pass. Website4ff3661c4ead0fc0b8df62c0be69cf17f5bf1685 publishes the Telos/Filecoin cards and pinned guides/C# links. All95client tests pass. Public HTML164814bytes/SHA2564853a50e7c7ef72aa63044d53d7c672c04b5723676a61dcc2e88f38749c545b0 and both scripts match exact git blobs. Browser interaction remains open; generic private demo records copy identity/name/description/provenance, not all native metadata.

Public proof: TestResults/TelosPublicSourceCurrent/public-assets-observation.json. Script versions remain cql-azure-blob-v1/cql-duration-v2; no JavaScript behavior change. Guide9b59ca337 and C#7c498e0f are pinned. This is HTTP/asset evidence, not browser interaction. Original source/visitor/receipt journals remain frozen; no reapply/redeploy.

## Exact next step

Qualify the next red shipping-provider scope, starting with EOSIOOASIS public account metadata/primary network docs. No EOSIO source/CQL/hosting qualification yet. Chainlink feeds remain research-only. Full metadata payload mapping and broader ORM/HyperDrive acceptance remain red; hosting/browser deferrals unchanged.

## Evidence and retained state

- `TestResults/TelosPublicSourceCurrent/GuardedDotNetContinuation/qualification.json`: 2391bytes; SHA256 `2897b09b77b9405cae82883152087205307e0b7f6d9e167e9db7883a60d4f63b`.
- Stable `LocalState/COSMIC/HostedTelosPublicSourceCurrent/source.json`: 314bytes; SHA256 `ccb1d5f2d365399fb7f879a07b2bd6bb5951bcaefa386f2741cddae7bc48be83`.
- Original Python failure: TestResults/TelosPublicSourceCurrent/qualification.json.
- Original correct chain reply and false probe comparison: GuardedDotNet/1-eth_chainId.json and qualification.json.
- Three durable qualification/continuation intents under the same LocalState directory; retain all, never replay. Offline helper output is regenerable under TestResults/TelosPublicSourceCurrent/Offline.
- Offline regression: `pwsh -NoProfile -File Scripts/Sandbox/Test-TelosGuardedProbe.ps1` passes1contract. No network/provider activation/DB/source writes.

[Official network and current endpoint](https://docs.telos.net/build/network-info/) · [Legacy endpoint guidance](https://docs.telos.net/evm/smart-contracts/hardhat_sourcify/) · [Resource ledger](ENVIRONMENT_AND_CLEANUP_LEDGER.md).

- `TestResults/TelosPublicSourceCurrent/telos-controls.trx`: 28748bytes; SHA256 `520b37491a6be1aff40b47067924da3fed0d9c44c3155c8d067e87d5a856172f`.

- `TestResults/TelosPublicSourceCurrent/telos-native.trx`: 2843bytes; SHA256 `62b49f2ed2601c5fc3bb860f07af8e1f8676875f2e6aa3e383ec53e06394bac6`.

- `TestResults/TelosPublicSourceCurrent/console-native.log`: 1440bytes; SHA256 `4f4891e85e1923443350181133f30fa1ef86a286558a79b89450801a3bd8b780`.

- `TestResults/TelosPublicSourceCurrent/telos-core-admission.trx`: 3294bytes; SHA256 `f21d5e58aa9ca9cb7c363fdcb02db9f2436be03e721258be53bc837e6c832b44`.

- `TestResults/TelosPublicSourceCurrent/telos-api-admission.trx`: 4938bytes; SHA256 `647539e5f06cb96b3ca1cbce51ccc1b8323f3b5441c320a3fbf6273cddfbb15c`.

- `TestResults/TelosPublicSourceCurrent/mongo-http-native.trx`: 3353bytes; SHA256 `4ad3fde7094af27ec7771aa3fe45690d4fe68e4b9cfcf93810762ef9253c20cb`.

- `TestResults/TelosPublicSourceCurrent/telos-prepared-planner.trx`: 3329bytes; SHA256 `3f4f4ef2acffcec88424f99267acafc3b525cc4e92d44bcd06c739d9b85eb54d`.

- `TestResults/TelosPublicSourceCurrent/telos-mongo-native-summary.json`: 223bytes; SHA256 `ba48f4e7ef966f59e68dd352f8bc764fa008ac654fc4e3a58726d4d328402433`.


Hosted immutable evidence:
- `TestResults/HostedCqlIntegrationCurrent/TelosOASIS-native-http.json`: 13583bytes; SHA256 `a47f0078e31730fdaf95fe482c4d9ceddb29a15f18683586f5d1499341051198`.
- `TestResults/HostedCqlIntegrationCurrent/TelosOASIS-client-http-flow.json`: 36427bytes; SHA256 `9800d69b59187504fb153b95d0c195c4cb8c2197ae1e7c5ee432c55bf2805dd5`.
- `TestResults/HostedCqlIntegrationCurrent/TelosOASIS-isolation-http.json`: 5116bytes; SHA256 `0a799efbec630fc1d9eeeeb7cdfda112e2b5bd1f953a21712962b98785679124`.
10 November: Telos public native and paired browser presets rendered 3/2 rows each. Original-owner private paired browser remains open. No local files were generated.

11 November UTC: TelosOASIS RPC-reported finalized balance presets returned 3 full and 2 filtered rows in the live Development WEB4 CQL Playground. Original-owner paired browser verification remains open.


5 December 2026 (UTC). Track 9 shipping-browser CI verified native full/subset 3/2, original-owner private paired full/subset 5/4, two exact SQLite and Neo4j copies, zero new saves on repeat preparation, and zero private rows for a separate visitor. Both sessions were revoked, and the owned API, databases, Docker network and proxy were removed. The receipt uses a fresh exact owner cohort. [Real shipping-browser CI 47491266547](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47491266547). Sandy (GPT)
