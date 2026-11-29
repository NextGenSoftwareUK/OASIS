# Shared place visits on SQLite — 2026-11-29

The isolated native SQLite place-visit case passed 1/1 with zero skips on root `b5fd496d06780745361b8ea8aac0d8fe16e73b79` and Core `5ab2a13727997a6b4e2ac463ae6fc173affaf6a1`. [CI run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46256216551) and TRX archive 15307359035 (1,404 bytes, GitHub SHA-256 `08bcf32a1443452eef1eb3e8e70816ae17fcae2e1a50ecc22e5ca97db3d09b3b`).

The shipping SQLite provider preserved shared presence across app labels, awarded 100 Karma for the first visit and 50 for the return, rejected cross-app replay with the expected reason, and prevented another award on same-app replay. A fresh manager read both app labels, both transaction descriptions, and the 150 balance. Native avatar detail readback returned two audit records.

The first native run exposed incompatible readers and writers for SQLite holon metadata. The successful candidate uses the same canonical storage codec in both directions. The temporary Karma-specific conversion was reverted. The broader manifest job separately reported pre-existing public manager signature drift.

The test disposed its unpooled SQLite connection and deleted the disposable database directory in its finally block. No shared Atlas calls or local runtime, database, or build outputs were created. Owned temporary patch files and Git indexes were removed. Live catalogue, WEB4 HTTP, rendered OPORTAL, and Unity acceptance remain open. The provider baseline stays 133/163 and the selected portal cohort stays 25/25. No owner actions added.
