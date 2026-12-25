# DNA template defaults: work log

## 25 December 2026 (Claude, batch 8 builder)

- `Scripts`-free check added: `.github/workflows/shipped-dna-boot.yml` boots each shipped template through the BootLoader
  harness (`--shipped-dna`) and requires SQLite active. First run (ea92bec924) is against the unchanged templates.
- STARDNA Default and OAPP Console NuGet DNA: stay on `OASISHyperDrive2`; failover and load balancing are
  `SQLLiteDBOASIS`, V2 replication off, the four sign-in/account check lists use SQLite.
- Typed defaults in `OASISHyperDriveConfig` match. A DNA that omits `AutoReplicationEnabled` now gets `false`.
- DNA reference documents the local install and how to add MongoDB.
- Published package carrying the old template: `NextGenSoftware.OASIS.STAR.DNA` (last recorded publish 2.0.6). Nothing
  was published. The OAPP Console NuGet template is not in the publish workflow.
- Not updated: `OASIS_DNA_SYSTEM.json`, every copy still on `Legacy`, Railway.
- Open: CI results (runs queued); Warp's `work/warp-two-way` edits the same files and will need merging.
