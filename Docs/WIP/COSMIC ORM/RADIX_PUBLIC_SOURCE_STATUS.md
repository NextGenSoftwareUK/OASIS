# Radix public source qualification

Updated 1 November 2026. Native CQL50/50 tests and actual console3/2 pass; API enrollment/local HTTP/hosted/browser remain open. Earlier Python denials below are retained history, not a global endpoint failure.

## Observed access

The documented Mainnet Gateway `https://mainnet.radixdlt.com` returned HTTP403 for read-only `/status/network-configuration` and `/status/gateway-status` POSTs. No network configuration, ledger state, resource/entity records or native filters were observed.

A separate bounded denial diagnostic returned403with server `cloudflare`, JSON content type, body indicators `cloudflare`/`access denied`, and no retry-after or proxy-block-reason header. This identifies a Cloudflare-fronted denial, not its policy cause. Do not infer chain outage, archive/payment requirements or a canonical SDK bug. No after-failure fallback or repeated acceptance attempt.

- Raw `TestResults/RadixPublicSourceCandidateCurrent/shape-readiness.json`, 220bytes; SHA256 `6b3991b74ff016786b1381c95d99ea3f38ab7b1946eb2ff75a0071a1625acff1`.
- `denial-diagnostic.json`, 596bytes; SHA256 `661d290229bd5d7562e3f9f7aa53eccdd225c28e7c8fc192035864f82a13afbc`.
- No sourceOwner/catalogue, blockchain account, key, SDK/runtime install, database or local process/port. Existing Radix signed-storage client was inspected only; not executed or certified.

## Initial design — historical, implemented in milestone below

Official docs identify Mainnet network ID1and `_rdx` addresses. A future explicitly qualified Gateway profile could read a small enrolled resource/entity catalogue with native `/state/entity/details` membership and an acknowledged `at_ledger_state`, if the actual endpoint proves those contracts. Bech32M/checksum/entity type, exact decimal strings, complete identities, ledger-state equality, response budgets, cancellation and public visibility need implementation/tests before any CQL grant. Do not reuse ordinary Bech32 validation or silently drop a requested ledger state.

Next: qualify suitable documented free access without a new runtime or blind retry; continue exact Elrond hosted gates first. No David action/account request yet. Full ORM/owned Radix writes remain outside this failed public-read probe.

Primary references: [Mainnet environment/Gateway](https://docs.radixdlt.com/docs/concepts-environments/), [network APIs](https://docs.radixdlt.com/docs/network-apis/), [well-known resources](https://docs.radixdlt.com/docs/well-known-addresses/).

## Guarded native transport and entity contract qualified

Both local Node24and the existing dev container returned200for network/gateway status. Local PowerShell7.6.5/.NET10.0.11 then used the **actual built Coref41b2a1 `NativeConnectionGuard.CreateGuardedHttpHandler`** and also returned200. No production transport change, guard suppression, alternate endpoint, user agent spoofing, API key or account was needed. Python urllib403is client-specific in these observations; its policy/TLS cause is not established. Do not treat that probe as evidence the shipped .NET reader cannot connect.

Four guarded .NET POST reads (network, status, entities3, entities2) returned exact Mainnet identities and complete native address sets at requested/returned state version **566676604**. Response order differs from request order; the adapter must map by address and restore selected order. One fungible and two nonfungible resource definitions,67character addresses; observed total supplies are exact strings, including `13563896903.306018702426495105`.

- `TestResults/RadixPublicSourceCandidateCurrent/entity-readiness.json`, 3191bytes; SHA256 `3dc5ff02cc03a9bc68805526d07c2350c4d63965ca932602791e4e0ad6e35f9f`.
- Full bounded public response bytes retained as network/status/entities-3/entities-2 `.response.json` in that folder, each hashed in the report. No sourceOwner/catalogue allocated yet.
- These are native API/transport observations, not shared-manager CQL, production SLA, independent consensus or cross-provider historical-snapshot proof.

Shared transport evidence in `TestResults/PublicSourceEgressCurrent/`:

| Evidence | Bytes | SHA256 |
|---|---:|---|
| reachability.json | 2377 | `f8f56280a20ac5eadfc432372cc63445fe93d35df3b1abb7feae3bb8bc3d2e72` |
| local-node-reachability.json | 2378 | `903d6b09622f38c69688a71f4b58b8f6c54cf45e95b23ba77cd96b08de9fd1bf` |
| dotnet-reachability.json | 1206 | `1a23703de60e4a691f77bb99c5b3d61f1e4235db91392426b22cdab7dbfa01ca` |

Exact next work: implement explicit read-only Radix resource-address CQL source with per-query ledger pinning, Bech32M/resource type validation, native decimal-string precision and complete page/cancellation checks; controlled tests, real shared manager3/2 and spaced C# guide; then query-only admission/planner/local HTTP before hosted rollout. Keep all access guards enabled and preserve successful/failed observations. No CQL/count grant yet.

## Native CQL and console milestone — 1 November 2026

Read-only adapter implemented: exact Bech32m resource identity/kind, signed192-bit scale18 supply strings, complete selected identities, optional explicit string metadata, per-query ledger tuple, budgets and cancellation. Focused MSTest50/50 pass, zero skips, including real HolonManager/LINQ3/2. Actual compiled console --radix-public also returns3/2 (full-query ledger566680138). Stable source/catalogue retained under LocalState/COSMIC/HostedRadixPublicSourceCurrent; no wallet/key/database or source writes.

- `TestResults/RadixPublicSourceCandidateCurrent/radix-source.trx`, 75493bytes; SHA256 `f1a6d9cb6310a7c9318388b512cca1425f60febc77695a56ab5153d6f0ba5a8d`.
- `TestResults/RadixPublicSourceCandidateCurrent/cli-native-execution.log`, 1530bytes; SHA256 `6cb7304932b1ae9caa3652d00c60397d2e384579f7fbe1e13fd7d3cc3fddec2b`.
- `TestResults/RadixPublicSourceCandidateCurrent/entities-explicit.response.json`, 25060bytes; SHA256 `8439d1f88dfbd2b4f9ea8c85fada1116b8a4335122878c5b61f4f73e184d23c7`.

Initial cache-only restore stopped NU1101; existing pinned toolkit2.2.2 then restored into the shared NuGet cache. Initial dotnet-run forwarded build switches to app/printed usage; direct execution of compiled CLI passed. Neither was a native query failure.

Next: query-only API admission/planner tests, local HTTP/Mongo federation, then hosted rollout/card/browser. Counts37 implemented/36tariff/34hosted/5browser. No full ORM/write/consensus claim. [Developer guide](../../Devs/RADIX_PUBLIC_RESOURCE_CQL_GUIDE.md).

## Query admission and local HTTP federation — 1 November 2026

API read-only enrollment/preset planning2, shipping GraphQL schema1, Core tariff1, configuration controls3 and local native HTTP1 all pass with no skips. Required explicit Radix project reference added to the shipping API after first build identified it missing. No fallback paths. Core task commit e4d6e4b274f719a9acee2a0b8a4150ec5e660299 pushed/ls-remote verified.

Actual native endpoint results: Radix3/2, Mongo+Radix5/4, foreign-private0, foreign-public pair3. Two SDK-owned private Mongo saves acknowledged,9receipts; controlled authentication/admission is test infrastructure, not production billing or replication proof. Exact marker-verified DB cosmic_cql_radix_http_demo dropped after success, Mongo owned process stopped/27029absent. Preserve original durable intent/ACKs/cleanup marker; never reseed this green cohort.

- `TestResults/RadixPublicSourceCandidateCurrent/radix-api.trx`, 6547bytes; SHA256 `ee5d0513a905594b7a9190a379d479d219f29822fbf3cea5988c125bd7919a36`.
- `TestResults/RadixPublicSourceCandidateCurrent/radix-tariff.trx`, 3294bytes; SHA256 `3897d26ade4229a8ab06613158ccbfa6ecebe196be913d64335bab2fccf37fae`.
- `TestResults/RadixPublicSourceCandidateCurrent/radix-mongo-http.trx`, 3353bytes; SHA256 `a69c1dba9696b430ded1c971e3924514fd477ed71e004a6627af4d94e9b1c92b`.
- `TestResults/RadixPublicSourceCandidateCurrent/radix-mongo-native-summary.json`, 223bytes; SHA256 `5a36344f3d765302e9271ab0bac8e67a91e0d6a2f2782e1088cbfeccd1d318fe`.
- `TestResults/RadixPublicSourceCandidateCurrent/config-tests.log`, 106bytes; SHA256 `383a12fba9b5b327054a24ce7e5739569c4f0b6621facd981f2d6a4271063b3c`.
- `TestResults/RadixPublicSourceCandidateCurrent/sdk-closure.log`, 388bytes; SHA256 `b18bbfd5e5fe62d2de36ddc0de77e6d344d7e93f30817b777092834f19a64885`.
- `TestResults/RadixPublicSourceCandidateCurrent/idle-worker-cleanup.json`, 75bytes; SHA256 `bd7160e6f1b926126dffa368b5dc48179fb36b078b174c099f47ea4094d5eec6`.

Next: prepare/review protected hosted configuration, selectively assemble verified release excluding red TRON adapter, verify artifact/dependency pins, publish, apply and run one original hosted cohort; then sandbox card/browser. Hosted count remains34; native/API support alone does not increment it.

Exact generated hosted candidate now passes shipping planner review1/1, zero skips: four presets, Mongo capability resolution, no native activation or live mutation. `TestResults/RadixPublicSourceCandidateCurrent/radix-prepared-review.trx`, 3329bytes, SHA256 `1a0c690d362c39ccbdb2ff69c2dd47e78cad2d4f336a20ffa2d97dd83f8e34bc`. Protected before/candidate journals retained; apply remains pending.

Selective release3852291f8 passes4/4 shipping API/preset/schema/actual-candidate checks, zero skips. Rebuilt TRON assembly SHA256 `9c8c199fb4610359fc712fcbe55a6f681ff98e3c69ea8876ba2c44367b6313f3` contains no unqualified TronPublicHeaderMetadataSource; source excluded. Release TRX SHA256 `4ba45426ddfa11ba75d448592a94098fd87365c9aa63996a9ed24805172ef979`; raw release-artifact.json and release-file-scope.json under TestResults/RadixPublicSourceCandidateCurrent. Dependency pins/gitlinks validate; no green write replay. Development publication next, settings application/live acceptance still pending.

App0b41c4b9-14b5-49c1-9ae3-5e0a532662f9 SUCCESS at parent1f39016fab6b05d842703c4083da110983cd9752/Coree4d6e4b. Guarded three-value application observed every value plus whole candidate exactly; canonical DNA unchanged. Single journalled settings rollout15f047fd-f965-4f8a-8f74-f54c86bb416e initiated. Preserve radix-public mutation/rollout intents and DPAPI outcome; no replay. Hosted acceptance not yet claimed.

## Live settlement race found — root fix locally verified

Both app0b41c4b9 and settings15f047fd succeeded at1f39016fa/Coree4d6e4b. Original hosted owner native3/2 and Mongo pairs5/4 pass; two private saves acknowledged. Repeat setup stopped503/SETTLEMENT_PENDING before reuse/replica/isolation completion. No new hosted count or card publication. Preserve original owner/copies/ACKs.

Exact failing lookup operation99031cee-f6e7-dfcc-dd54-16f033a7dda1 was read from the durable outbox without mutation: succeeded/settled, attempt1,15:02:57.513Z,28ms after HTTP failure. Background worker claimed the separately published pending settlement before the request could claim it. Root correction adds atomic EnqueueAndClaimAsync to the existing Mongo outbox, publishing immutable evidence and inline lease in one CAS. No response bypass, retry, alternate provider or re-execution. Expiry/released leases retain existing worker recovery. Four new native atomic/interleaving/expiry/immutability tests plus existing outage/lost-ACK recovery pass6/6; related stock execution regressions125/125.

- `TestResults/RadixPublicSourceCandidateCurrent/inline-settlement-native.trx`, 10503bytes; SHA256 `69bc9d7ba477bbfae207deb21f0f09dd62510ba50e96a62c9dc7d7f4e5bd6c53`.
- `TestResults/RadixPublicSourceCandidateCurrent/inline-stock-usage-corrected.trx`, 208664bytes; SHA256 `b10f53bae132470996d6ffd3a1212c22af4992ba44c077add6e5c3627d2b963d`.

Original evidence: TestResults/HostedCqlIntegrationCurrent/RadixOASIS-native-http.json and partial client-http-flow.json.progress.json; durable HostedQueryAcceptance-RadixOASIS contains two save ACKs and empty preparation-intents. Original-settlement-state.json records the read-only settled observation. Next publish verified atomic correction, then explicitly continue remaining read-only checks on the same cohort. No resave/replay of the failed operation or green stages.

Atomic correction selected releasef45ed83aa/Core8b79301 passes shipping API/preset/schema/actual-candidate4/4, zero skips. Rebuilt TRON assembly still excludes its unqualified query adapter. Release TRX SHA256 `2754953db18a7576f9db7beccc6a43fc4293570dafa96a9b0a2d7960ecb9a76e`; compact inline-release-artifact.json under TestResults/RadixPublicSourceCandidateCurrent. Existing six native/125related proofs retained. Next non-force verified Development publication, then explicit read-only continuation of original cohort; settings/source namespace unchanged.

Correction published to Development parent74aaa9b4daeadfad00ce9c667d78bb957f219ea8/Core8b79301b275536c04e7a971dc88d61735ebde96f, exact jobf4c02dbd-7e7d-4482-9e2c-1ee28f5e1cc6 BUILDING. No settings changes/replacement deployment. Durable original continuation evidence/manifest under HostedQueryAcceptance-RadixOASIS/settlement-continuation; verify hashes before resuming and forbid all saves in continuation. Remaining reuse/isolation/replica/card/browser gates open.

Explicit read-only continuation harness implemented: original manifest/evidence hashes, settled operation/server-log link, owner, two private ACKs and prior3/2+5/4provenance required. Pending save intents reject continuation. All mutation/unknown routes blocked. Normal preparation refuses an existing partial flow and acknowledged completed cohorts. Eight in-memory validator/route tests pass, zero skips; actual original manifest validates offline without network/writes. `TestResults/RadixPublicSourceCandidateCurrent/continuation-tests.log` SHA256 `a1a38cb9020cd70f98c098ee411c82cfe10d4e75f2f1015b536271313a28d7ac`. After correction jobf4c02dbd succeeds, run `python -B Scripts/Sandbox/Verify-HostedQuerySource.py RadixOASIS --prepare --continue-settled-read`; this retains prior native/federation proofs and performs only unfinished reuse/replica/isolation checks. No completed marker until those pass.

## Hosted acceptance complete

Correctionf4c02dbd SUCCESS at74aaa9b4d/Core8b79301. Original cohort completion ACK retained. Native3/2 and paired5/4 proofs from initial1f39016fa preserved; explicit continuation after the atomic settlement fix reused2copies with0new saves, verified foreign-private0/public3 and2matching replicas each on SQLite/Neo4j. Continuation sent no save requests; original two ACKs remain version1. Browser acceptance is open.

The original JWT expired during deployment. Only this owned test avatar's existing refresh credential was recovered from its exact native HolonId+Username, protected in DPAPI, then sent once to the normal avatar/refresh-token endpoint. Identity/subscription/ownership unchanged; rotated credentials/intent/ACK retained. This fixture recovery does not prove automatic visitor session renewal. Sandbox/session lacks refresh-cookie issuance: root fix queued immediately after card publication. No new owner or save replay.

- `TestResults/HostedCqlIntegrationCurrent/RadixOASIS-native-http.json` SHA256 `1b30a3480bb96308f6a51f8804fad7a3a891ee45d9508c87bc9f2d829a0d07cc`.
- `TestResults/HostedCqlIntegrationCurrent/RadixOASIS-client-http-flow.json` SHA256 `33cdd2a4cdb139e3a76bccfdf0cf944c7abe1b0aa3ab046f5546632977d123a0`.
- `TestResults/HostedCqlIntegrationCurrent/RadixOASIS-isolation-http.json` SHA256 `23c38e3fbf1d5abe6dd1585226486f13193402dd98b8b8dfaf95ac2e2dbc0019`.

Actual live admission has35unique query tariffs/32query-only profiles; admission SHA256 `0fb67d847620012fe9d67448584f81a82045db1da1c9fab2a8ef3b4d011fcdc2`. Earlier tariff headlines incorrectly included2locally scoped Azure/Oracle implementations. Implementation count37; hosted35; browser5/open30. Next publish card and fix guest-cookie renewal.

## Website publication verified

Website main0228db6adca82f3c457e30aa836b117d9690577d now serves the Radix card and pinned setup/C# links byte-identically (150955bytes, SHA25654588e7bd9c0368714d9b57b6f4f370c772d93b648665ada00d6a3dc8dbfca42). This proves publication, not browser interaction. Browser gate remains open. Original hosted cohort is complete/frozen. Next root fix is guest-session refresh-cookie issuance/retention and renewal, followed by remaining breadth (Starknet native adapter first).
10 November 2026 live browser: refreshed catalogue showed Radix available and exposed all four reviewed presets. The full public query was dispatched once and the browser reported a timeout. Preserve earlier HTTP and private cohort evidence. No automatic retry or new save occurred.

11 November UTC: Radix ledger-pinned public resource presets rendered 3 full and 2 filtered rows in the live Development WEB4 CQL Playground. The original-owner private paired browser check remains open.


5 December 2026 (UTC). The pinned shipping WEB4 API and Web4Site completed native 3/2 and original-owner private paired browser 5/4 on an owned runner. Two exact private copies were observed on each of SQLite and Neo4j, repeat preparation added zero saves, and the independent visitor saw zero private rows. Both sessions were revoked, the API shut down cleanly and the owned runner resources were removed. [Real shipping-browser CI 47492535069](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47492535069). Sandy (GPT)
