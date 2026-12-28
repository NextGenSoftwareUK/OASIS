# DNA template defaults: work log

## 25 December 2026 (Claude, batch 8 builder)

- Check added: `.github/workflows/shipped-dna-boot.yml` boots each shipped template through the BootLoader
  harness (`--shipped-dna`) and requires SQLite active. First run (ea92bec924) is against the unchanged templates.
- STARDNA Default and OAPP Console NuGet DNA: stay on `OASISHyperDrive2`; failover and load balancing are
  `SQLLiteDBOASIS`, V2 replication off, the four sign-in/account check lists use SQLite.
- Typed defaults in `OASISHyperDriveConfig` match. A DNA that omits `AutoReplicationEnabled` now gets `false`.
- DNA reference documents the local install and how to add MongoDB.
- Published package carrying the old template: `NextGenSoftware.OASIS.STAR.DNA` (last recorded publish 2.0.6). Nothing
  was published. The OAPP Console NuGet template is not in the publish workflow.
- Not updated: `OASIS_DNA_SYSTEM.json`, every copy still on `Legacy`, Railway.
- Open: CI results (runs queued); Warp's `work/warp-two-way` edits the same files and will need merging.
- Tech Lead read the live settings: WEB4 to WEB10 in dev, staging and production state their own values, so the new typed
  defaults change nothing deployed. The HoloNET sandbox source has no reference to OASIS DNA or HyperDrive settings.
- Took Warp's SQLite-only start-up test and blank-list fix (50693278dd).
- #650 (V2 everywhere) is held as a draft. Redo it here after the boot check passes: each copy keeps its current main
  store first in failover (SQLite second where that is MongoDB); only the local-install templates are SQLite alone.
- Prepared for the #650 redo (read only): the 22 `Legacy` copies matched in this repository all have MongoDB as main
  store today and also list SQLite, so each gets V2 failover `MongoDBOASIS`, `SQLLiteDBOASIS` in that order.
- First completed boot runs: unchanged, the STARDNA and OAPP templates are refused at start-up (`AutoFailoverProviders
  must contain at least one provider`), which confirms the fault (run 51814889451). With the new lists both start, and
  the typed-default tests pass (run 51815327655).
- API.DNA Default (`Legacy`) starts with no outside database, but on LocalFileOASIS after MongoDB times out, not on
  SQLite. Unchanged here; it belongs to the move of the `Legacy` copies.
- Fixed a compile error in the SQLite-only test (it called a method that exists only on Warp's branch).
- #650 redone on `work/dna-hyperdrive2-default` (281514055c): 22 copies get V2 lists matching their current switches.
  Failover is MongoDB then SQLite. Load balancing stays on only for API.DNA Development. V2 replication stays on only
  for the COSMOS, Pinata and IPFS harness copies.
- Behaviour change for all 22: the other providers in the old lists (Arbitrum, LocalFile and so on) are no longer tried.
- New CI job boots every MongoDB-first copy without a database (expects SQLite) and with MongoDB (expects MongoDB).
  Result pending. #650 stays a draft until it passes.
- Boot results: fix branch all green (run 51839279659). #650 redo (run 51839392111): every copy starts on SQLite with
  no database; with MongoDB, 19 of 22 start on MongoDB. The COSMOS, Pinata and IPFS harness copies have an empty MongoDB
  address, so they start on SQLite; the job now expects that for such copies.

## 27 December 2026: existing installs keep their store (#650 review, Claude)

- A DNA with no HyperDriveMode now carries its old StorageProviders lists and switches into the V2 settings on load.
- 21 copies (including the STARDNA and OAPP templates) use MongoDB, LocalFile, SQLite, with replication to MongoDB and SQLite.
- The C# typed default stays a single SQLite store with replication off: one store has nothing to replicate to.
- HyperDrive controller fallbacks report V2, not Legacy.
- Open: CI proof of LocalFile as main store, upgrade test with saved data (MongoDB and LocalFile), reviewer, one full run.
- STAR.DNA must not be republished until this is merged.
- 27 December: LocalFile passed sign-up, sign-in, save and load on CI; the list failure was the test not naming the owner.
  A missing using broke the next run; fixed (832f0bd364). Development merged (bc7749c77d), STAR ODK branch fix/650-keep-stores
  (57989c58d2) must merge to STAR ODK Development before #650. Checks on the merged tree are queued on test/650-upgrade.
- 27 December: LocalFile activation crash (WEB6 OrchestratorAdapterOwnershipTests). The null was in ProviderManager, which
  read OASISDNA.OASIS.StorageProviders without checking it; LocalFile itself was not at fault, and Development had the same
  fault. Fixed in Core fix/650-localfile-activation (c23ee13f8a) with tests in Core.UnitTests (287157e434). Not yet run on CI
  (waiting for WEB6 run 52217127155 to start). Core branch must merge to Core Development before #650.
- 28 December: the upgrade job on CI found that the templates named one store for avatar sign-in while the main store was
  another, so sign-in was refused under HyperDrive V2. Every copy now names each failover store there, and the upgrade
  translation adds them for files with no HyperDriveMode. Also seen, not changed: under explicit Legacy settings, verifying
  an email fails when a store in the failover list is unreachable.
- 28 December (later): after review, the upgrade translation adds only database stores to the sign-in list. The upgrade
  check now also saves and changes records, lists sessions and signs out everywhere. Development merged in (Core branch
  933db1604e, STAR ODK branch d29d952627). Open: review of the difference, then the boot checks and one full run.
- 28 December (later): every DNA copy except the old-settings test fixture now sets `SubscriptionConfig.PlanType` to "",
  with a test; the DNA sync tool never inserts a plan. Open: CI on this commit; Warp's change to the class default before
  any package is republished.

## 28 December 2026: tests that relied on the old default mode (batch 8 builder (Claude))

On 7ee4a12338 the OCHAIN anchor harness and 24 WEB4 unit tests failed: each built a DNA with no HyperDriveMode, which now means OASISHyperDrive2. Those sites now name Legacy, the mode they ran under before. Not compiled or run yet; CI must confirm, including the tests that failed only through shared provider state. Core and DNA unit tests have not run on the new head.

## 28 December 2026: template sign-in test, Legacy note, WEB5 address (batch 8 builder, Claude)

- HyperDriveMode: the class default and every DNA copy that has the key already say OASISHyperDrive2. No default changed. OASIS_DNA_SYSTEM.json has no such key.
- Legacy sign-in: master refuses every Legacy token; Development and this branch accept them (b35849aca9). The DNA reference now says which is which.
- New test TemplateSignInTests (real LocalFile store, shipped template's mode and session settings, shipped JwtMiddleware), with a step in shipped-dna-boot.yml. Not yet run.
- OASIS.Web6.Web5BaseUrl is now empty in every template copy, including STAR ODK (c34e78d on fix/650-keep-stores). No deployed DNA changed.
- Open: removing OASIS.Web6.Web4BaseUrl (still read by StarnetContextManager as a fallback) and emptying the C# Web5BaseUrl default wait for each environment to have its own address. Agreed with the deep audit session (28 December): its later WEB6 branch removes Web4BaseUrl (class, every copy, DNA reference), empties the Web5BaseUrl class default and keeps StarnetContextManager, once each environment has its own address.

## 28 December 2026: V2 failover list, Warp rule (batch 8 builder, Claude)

- LocalFileOASIS removed from OASISHyperDriveConfig.AutoFailoverProviders in the shipped copies (it was not replicated to). Failover and replication are now MongoDB and SQLite. StorageProviders lists and the upgrade of older files are unchanged. Not run.

## 28 December 2026: merged Development with PR 883 (batch 8 builder, Claude)

- Merged 5a6ebe460c (BlockscoutOASIS DNA block) with no conflicts. Nothing had compiled it; this run does.

## 28 December 2026: template boot fix and second Development merge (batch 8 builder, Claude)

- Boot jobs failed at c45f934e81: they expected LocalFile as the no-MongoDB store. Now SQLite, matching the V2 failover list.
- Merged Development again (Core and STAR ODK merged in their branches, no file conflicts).
