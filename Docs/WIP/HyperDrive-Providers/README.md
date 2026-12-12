# HyperDrive provider work

Transient provider reports live here. Begin with the current status; do not load chronological archives during routine recovery.

## Start here

- [CURRENT_STATUS.md — phase, next action and commands](CURRENT_STATUS.md)
- OPORTAL work moved to [../OPORTAL](../OPORTAL/README.md) on 4 December 2026.
- [PROVIDER_MATRIX.md — per-provider baseline inventory](PROVIDER_MATRIX.md)
- [Current release gates and pending inputs](HYPERDRIVE_V2_CURRENT_RELEASE_GATES.md)
- [Current environment inventory](ENVIRONMENT_INVENTORY.md)
- [Current cleanup ledger](WORKSPACE_CLEANUP_LEDGER.md)
- [Current I/O verification scope](HYPERDRIVE_V2_PROVIDER_IO_COVERAGE.md)
- [Evidence paths/hashes and relocation limits](EVIDENCE_LOCATIONS.md)

Open a provider-specific audit only when working on that provider. The default status/summaries/README recovery set is under 300 lines; the matrix is an on-demand lookup.

Keep CURRENT_STATUS under 100 lines and each current summary under 150. Update status at each milestone; retain at most ten recent entries and roll older entries verbatim into Archive. New raw evidence belongs in TestResults, not docs. Source review/registry metadata and hashes do not constitute full implementation or live certification.

[Archive index](Archive/ARCHIVE_INDEX.md) preserves exact historical hashes, including the old README and superseded handoffs. Read archives only for a specific historical question; they are not resume instructions.

## Latest acceptance — 28 November

Native baseline129/163storage/specialized rows within238projects (75non-storage). Hash-bound registry129/129; original retained recovery70/70,0missing. Actual Zilliz REST adapter CI46203812436passed52/52and2provider-key modes; managed cloud scope remains separate. Holo Unity46209140460accepted52/52plus2key modes on official0.7.1; Android/device scope separate. OPORTAL23/23selected journeys; global HyperDrive gates and whole-portal acceptance open.
