# M20 native type-fragment inheritance — implementation decision

2026-11-28 gpt-cosmic, claims1119f2d6, work/gpt-q50. Main150/168 extension4/13. Proposed implementation; **not built or credited**. Released design-only claim resumed without requiring an owner decision.

## Native invariant

One logical entity has one authoritative root and one required atomic fragment for each declared derived type segment. Base fields remain on the root; declared derived fields belong only to their segment. Immutable hierarchy/segment descriptors preserve stable identities, discriminator resolution and model/filter-bypass copies. Reuse shipping split ownership, conditional writes, held transactions, hydration and root/part deletion. Do not mutate existing records, backfill or change live storage while implementing this opt-in model.

A model-bound fragment field must remain distinguishable from root metadata. Its scalar value must be looked up natively before user filters, ordering, projection, grouping or windows. Base queries materialize the actual declared runtime subtype and hydrate its complete segment chain. The existing explicit split-field refusal stays until the native translation is enrolled. Storage layout or post-page hydration alone does not qualify M20.

## Shared and provider work

- Core: frozen storage-strategy and fragment-field descriptors, bounded declared ownership/alias/domain validation, immutable builder snapshots, model-bound expression paths and explicit capability admission. No metadata merge, implicit client evaluation or browser engine.
- MongoDB: protected same-collection lookup before CompileSource predicates in both source branches; reuse source error envelopes and FinishDescendantEnvelope so errors survive paging/Take0.
- SQLite: shared protected source relation/correlated operand plus same-transaction integrity proof, extending ValidateEntityCompositionAsync patterns across row/scalar/group/projection/set builders.
- Neo4j: protected optional match and exact native projection lookup before CompileCqlSource parent predicates, carrying fragment validity through existing protected error sentinels.

Fragment identity, root-parent binding, uniqueness, current actor/tenant visibility and source budgets must be verified. Missing or inaccessible required parts return a real error, never a null value, dropped root or successful zero count. Decoder validation may validate native integrity envelopes; it must not run user predicates or joins in memory. Classic split IDs retain their SHA-1 algorithm. New opt-in TPT segments use a captured 32-hex key and per-nibble modular addition with an explicit zero swap, computable natively in all three stores without JavaScript/plugins or client query loops. Exact ID plus parent/name/current-read-policy proof is required; parent/name lookup alone is insufficient. No TPT data has been deployed or written; no backfill/migration is introduced.

## Representative acceptance

One base/two-derived three-store journey: physical field separation; base runtime hydration; derived native predicate/order/projection/paging; acknowledged update and atomic delete; missing/foreign fragment error. Actual WEB4 build, exact disposable cleanup and native source/commit receipts. Retain accepted cohorts and defer scalar variants, benchmarks, exhaustive cross-products and hosted image/package acceptance. Full M20 remains open until this invariant is implemented and native evidence inspected.

### 2026-11-28 22:38 UTC — structural capture implemented, not enrolled
Core809a154d captures bounded immutable hierarchy segments, assembly-qualified stable names, duplicate-name refusal, per-segment storage keys and immutable part-property lists. Existing split callers retain property-name defaults. No builder/query/native provider enrollment; Root source remains pinned to d96 for accepted XML/diagnostics. This is not M20 functional/native completion and must not be swept into a deployment as such. Native fragment lowering/guard proofs are the next implementation work.

### 2026-11-28 23:08 UTC — per-type model and fragment query intent implemented; native0/3
Core 5361c9835549047afe207ca397fc4a66e3501634 adds opt-in UseTablePerType, immutable inherited/root/segment aliases, guarded ownership/domain admission, model-owned fragment markers/paths, root metadata exclusion and frozen filter copies. Query/projection capabilities refuse unenrolled fragments before I/O; no shipping provider is enrolled, no managed query fallback, no M20 native credit. Native source enrichment/required-part integrity remains next.

Qualification decision: one existing M17 CI cohort (3managed controls including2newmodel controls +9native existing materialization cases +actualWEB4/exactcleanup) checks changed shared model/metadata paths. Commit skips automatic broad reruns; explicitly dispatch that one cohort under queue20. Preserve accepted CQL/XML cohorts; requalify their changed native paths with the coming actual fragment translations. No local build/env/database/worktree or Atlas/PIPER calls. Model/intent source excluded from deployedff89; main150/168 extension4/13.

### 2026-11-28 23:44 UTC — model controls qualified; exact identity implemented
CI46200218454 on Root7f9a14fb/Core5361c983 passed3managed controls and9retained native materialization cases, actualWEB4 and exactcleanup; all12entries inspected in RAM. This qualifies model/admission changes only, native inheritance remains0/3. Corece9c1440 preserves fragment ownership in path comparisons; Core8d8acd78 implements native-translatable TPT identities and typed UTC fragment values without changing classic split storage. Native SDK source enrichment remains in progress, not deployed.

### Native Mongo source implementation draft
Protected native exact-ID fragment lookup and typed scalar renderers implemented; capabilities remain unenrolled. Required integration before enrollment: snapshot ownership, aggregate whole-source budgets, final carrier decoding, all scalar/group/window consumers and empty-window validation. Explicitly unsupported application/tenant filters, graph/indexed/relationship and shared/inherited access compositions are refused. No M20 native credit, no deployment. CI compile and retained materialization controls qualify this intermediate source only.

### Native source ownership and whole-source proof
Mongo source bounds10,000 root-segment work units and64MiB root+fragment payload before businessfilters/windows; protected sentinel survives empty/page/scalar execution. All applicable runtime subtype segments are validated even for basequeries. Commands require actual SDK snapshots for protected sources without requesting unrelated membership checks; held sessions remain borrowed. Final entity decoding strips carriers only after payload accounting. This source is unenrolled and awaits compile/native provider tests; no M20 credit.

### Mongo native execution qualification requested
Feature-only Mongo query/projection capabilities now admit type-fragment paths under explicit protected-source profile restrictions. Existing focused cohort adds one Mongo inheritance journey (8groups/18timings/5IDs/6ackops) alongside9materialization cases and actualWEB4. SQLite/Neo4j remain unenrolled. No native credit before evidence inspection; no deployment of this implementation.

### Native SQLite/Neo4j complete-source guards implemented
SQLite same-serializable-owner native aggregate proof covers runtime-required parts before row/scalar/projection/group/set/keyed windows. Neo4j shared source validates native projection/ID/parent/access with bounded native references and a protected budget sentinel before businessfilters/windows. Both remain unenrolled pending representative CI; all source profiles explicitly refuse unsupported tenant/graph/relationship/catalogue compositions. No native acceptance or fullM20 credit.

### 2026-11-29 — M20 representative functional breadth accepted3/3
Exact6d46756b/Core8d8acd78 passed46205429933:3managed controls,9retained materialization cases,3native inheritance journeys, actualWEB4 and exactcleanup. Nativejourneys cover8groups/store; source runner validates5ownedIDs/6ackops/18timings and evidence before success. Retained artifact12entries/TRX[3,12] inspected. Detailed inheritanceJSON omitted by old uploadlist, now corrected; preserve accepted functional CI, qualify changed SQLite budget and XML aliases in next cohesive batch. Source flagfullM20Complete=false remains conservative legacy runner bookkeeping; acceptance is named functional M20 breadth, not all EFcrossproducts/deployment. Main151/168; explicit unsupported crossfeature profiles retained.
