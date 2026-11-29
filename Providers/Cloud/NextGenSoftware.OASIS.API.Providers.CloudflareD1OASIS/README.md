# CloudflareD1OASIS

Uses the shared OASIS record, graph, index, serialization, import/export and version policy over real parameterized D1 SQL.

The existing public constructor accepts accountId, databaseId and apiToken and uses the Cloudflare hosted query API. Obtain credentials from the deployment secret store. HTTP requests and responses are disposed, and final provider disposal closes its owned client.

FromLocalExplorer(explorerApi, databaseId) explicitly selects Cloudflare's first-party local D1 Explorer raw API. Supply the loopback API root advertised by that specific installed Explorer, ending in /api/. The pinned SDK uses /cdn-cgi/explorer/api/; newer tool versions may advertise another explicit root. It does not rewrite hosted requests or fall back after a failure. The response format is selected by this factory, not guessed from a failed parse. The same SQL/record policy is used for both transports.

Canonical records use oasis_records_v2(record_key TEXT PRIMARY KEY,record_value TEXT NOT NULL). Prefix selection uses escaped SQLite GLOB and the primary-key index rather than interpolated SQL or unscoped client-side filtering. Parameters carry all keys and values.

Activation checks the former oasis_avatars/oasis_avatar_details/oasis_holons tables. Populated legacy tables cause CLOUDFLARE_D1_LEGACY_MIGRATION_REQUIRED before the canonical catalogue is created; their data is preserved. A reviewed explicit migration is required before deploying this record policy over populated legacy stores. It does not silently conceal existing records or fabricate converted values.

Native core-storage-v2 passes26sync+26async plus2fresh-provider key modes against unmodified Miniflare4.20260730.0/workerd and its official Explorer API in CI46241178097, with independent native count0 and all owned cleanup. The unchanged populated-legacy refusal/preservation proof is retained from46240324621. This is a local native baseline, not hosted acceptance. Managed API/authentication/durability, legacy migration, other interfaces and global HyperDrive admission remain separate gates.

[Cloudflare local D1](https://developers.cloudflare.com/workers/testing/miniflare/storage/d1/). [Official Explorer API](https://developers.cloudflare.com/workers/local-development/local-explorer/). [Scoped progress](../../../Docs/WIP/HyperDrive-Providers/CLOUDFLARE_D1_NATIVE_2026-11-29.md).

Default DeleteHolon(Guid/key) retains an owned tombstone through the shared lifecycle, preserving D1's previous soft-delete default. DeleteHolon(Guid,bool softDelete) and its async form permit an explicit permanent purge when softDelete is false. Current-load/raw-collection tombstones carry deletion flags; parent membership excludes deleted children. Two scoped native modes pass in CI46243576954 with independent native count0 and complete owned cleanup; the earlier52baseline is retained without replay.
